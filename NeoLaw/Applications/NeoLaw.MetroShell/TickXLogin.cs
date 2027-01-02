using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Threading;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

// Test-only authenticated desktop session and protected connector transport.
internal static class TickXLogin
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(12) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal sealed record Session(long StaffId, string DisplayName, long SessionId, string Workstation,
        DateTimeOffset ExpiresAt, string[] Roles, string[] Permissions);
    private sealed record LoginReply(string Token, Session Session, bool TestOnly);
    private static volatile string? _token;
    private static long _workspaceStaffId;
    private static volatile bool _locked;
    private static volatile bool _connectorReachable;
    internal static bool ConnectorReachable => _connectorReachable;
    internal static void MarkConnectorUnavailable() => _connectorReachable = false;

    // A refused loopback connection is a SocketError result, not an exception.
    // Only the readiness timer probes the listener; other background polls stand down.
    internal static async Task<bool> ProbeConnectorListenerAsync(CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return false;
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            using var args = new SocketAsyncEventArgs { RemoteEndPoint = new IPEndPoint(IPAddress.Loopback, 8765) };
            var result = new TaskCompletionSource<SocketError>(TaskCreationOptions.RunContinuationsAsynchronously);
            args.Completed += (_, e) => result.TrySetResult(e.SocketError);
            if (!socket.ConnectAsync(args)) result.TrySetResult(args.SocketError);
            var error = await result.Task.WaitAsync(ct);
            return _connectorReachable = error == SocketError.Success;
        }
        catch (SocketException) { return _connectorReachable = false; }
        catch (OperationCanceledException) { return _connectorReachable = false; }
    }
    private static bool _closing;
    private static System.Windows.Threading.DispatcherTimer? _monitor;
    internal static string DraftScope => $"staff:{_workspaceStaffId}";
    internal static HttpMessageHandler CreateProtectedHandler() => new SessionHandler();
    private sealed class SessionHandler : DelegatingHandler
    {
        internal SessionHandler() : base(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false }) { }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, System.Threading.CancellationToken ct)
        {
            var uri = request.RequestUri;
            var token = _token;
            if (uri is null || uri.Scheme != "http" || uri.Host != "127.0.0.1" || uri.Port != 8765)
                throw new InvalidOperationException("Unexpected TickX connector destination.");
            if (_locked || token is null) return new HttpResponseMessage(HttpStatusCode.Unauthorized);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            try
            {
                var response = await base.SendAsync(request, ct);
                if (response.StatusCode == HttpStatusCode.Unauthorized) QueueSessionLock(token);
                return response;
            }
            catch (HttpRequestException)
            {
                // A financial submission may have reached the server. Propagate
                // the real failure so existing recovery logic retains the request.
                MarkConnectorUnavailable(); throw;
            }
        }
    }
    private static void QueueSessionLock(string token)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (_closing || token != _token || dispatcher is null || dispatcher.HasShutdownStarted || dispatcher.HasShutdownFinished) return;
        dispatcher.BeginInvoke(new Action(() => { if (!_closing && token == _token) LockWorkspace(); }));
    }

    // Read-only readiness check: catch expected transport failures at the HTTP boundary.
    // Never synthesize an HTTP response for financial submissions or their recovery calls.
    internal static Task<T?> ReadPostingHealthAsync<T>() where T : class =>
        ReadPassiveAsync<T>("/health/posting", CancellationToken.None);
    internal static Task<T?> ReadPassiveBinderQueueAsync<T>(CancellationToken ct) where T : class =>
        ReadPassiveAsync<T>("/pos/binder/queue", ct);
    private static async Task<T?> ReadPassiveAsync<T>(string path, CancellationToken ct) where T : class
    {
        string? token = _token;
        if (_locked || _closing || token is null || !ConnectorReachable || ct.IsCancellationRequested) return null;
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await Http.SendAsync(request, budget.Token);
            if (_closing || _locked || token != _token) return null;
            if (response.StatusCode == HttpStatusCode.Unauthorized) { QueueSessionLock(token); return null; }
            if (!response.IsSuccessStatusCode) return null;
            var result = await response.Content.ReadFromJsonAsync<T>(Json, budget.Token);
            return !_closing && !_locked && token == _token ? result : null;
        }
        catch (HttpRequestException) { MarkConnectorUnavailable(); return null; }
        catch (OperationCanceledException) { return null; }
        catch (JsonException) { return null; }
        catch (NotSupportedException) { return null; }
    }

    private static bool _polling;
    private static async Task ProbeAsync()
    {
        if (_polling || _locked || _closing || _token is null || !ConnectorReachable) return;
        _polling = true;
        string token = _token;
        try
        {
            using var request = Authorized(HttpMethod.Get, "/auth/probe");
            using var budget = new System.Threading.CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var response = await Http.SendAsync(request, budget.Token);
            if (token != _token || _closing) return;
            if (response.StatusCode == HttpStatusCode.Unauthorized || response.StatusCode == HttpStatusCode.Forbidden) LockWorkspace();
            else if (response.IsSuccessStatusCode)
            {
                var session = await response.Content.ReadFromJsonAsync<Session>(Json, budget.Token);
                if (session is null || session.StaffId != _workspaceStaffId || session.SessionId != Current?.SessionId) LockWorkspace();
            }
        }
        catch (HttpRequestException) { MarkConnectorUnavailable(); }
        catch (OperationCanceledException) { }
        catch (JsonException) { LockWorkspace(); }
        finally { _polling = false; }
    }
    private static void LockWorkspace()
    {
        if (_locked || _closing || _workspaceStaffId <= 0) return;
        _locked = true;
        // The server has rejected this session. Drop the stale credential immediately.
        _token = null; Current = null;
        // Modal on the UI thread; existing draft and pending-operation state remain in memory.
        var login = new TickXLoginWindow(_workspaceStaffId) { Title = "TickX — Workspace locked" };
        if (login.ShowDialog() == true && Current?.StaffId == _workspaceStaffId)
        {
            _locked = false;
            if (Application.Current.MainWindow is MainWindow shell) shell.AttachTickXOperator(Current);
        }
        else if (login.ExitRequested) { _closing = true; _monitor?.Stop(); Application.Current.Shutdown(); }
        // Otherwise closing the lock dialog is prevented.
    }

    internal static Session? Current { get; private set; }

    internal static async Task<string?> SignInAsync(string username, string password, long expectedStaffId = 0)
    {
        try
        {
            using var response = await Http.PostAsJsonAsync("/auth/login", new { username, password, workstation = Environment.MachineName });
            if (response.StatusCode == HttpStatusCode.Unauthorized) return "Username or password not accepted.";
            if ((int)response.StatusCode == 429) return "Too many attempts or service busy. Try again later.";
            if (!response.IsSuccessStatusCode) return "Test authentication unavailable. Check the connector configuration.";
            using var payload = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (payload.RootElement.ValueKind == JsonValueKind.Object &&
                payload.RootElement.TryGetProperty("token", out var tokenValue) &&
                tokenValue.ValueKind == JsonValueKind.String && tokenValue.GetString() is { Length: 64 } candidate)
            {
                try { _ = Convert.FromHexString(candidate); _token = candidate; } catch (FormatException) { }
            }
            var reply = payload.RootElement.Deserialize<LoginReply>(Json);
            if (reply is null || !reply.TestOnly || reply.Token is not { Length: 64 } || !Uri.IsHexDigit(reply.Token[0]) || reply.Session is null)
            { await SignOutAsync(); return "Unexpected authentication response."; }
            try { _ = Convert.FromHexString(reply.Token); } catch (FormatException) { await SignOutAsync(); return "Invalid session response."; }
            _token = reply.Token;
            using var request = Authorized(HttpMethod.Get, "/auth/session");
            using var check = await Http.SendAsync(request);
            if (!check.IsSuccessStatusCode) { await SignOutAsync(); return "Session verification failed. Please retry."; }
            var info = await check.Content.ReadFromJsonAsync<Session>(Json);
            if (info is null || info.StaffId <= 0 || info.StaffId != reply.Session.StaffId || info.SessionId != reply.Session.SessionId ||
                string.IsNullOrWhiteSpace(info.DisplayName) || info.SessionId <= 0 || info.ExpiresAt <= DateTimeOffset.UtcNow || info.Permissions is null || info.Roles is null)
            { await SignOutAsync(); return "Session identity could not be verified."; }
            if (expectedStaffId > 0 && info.StaffId != expectedStaffId) { await SignOutAsync(); return "Use the original operator account to unlock this workspace."; }
            Current = info;
            _connectorReachable = true;
            return null;
        }
        catch (JsonException ex)
        {
            System.Diagnostics.Debug.WriteLine($"TickX authentication JSON mismatch: path={ex.Path}, line={ex.LineNumber}, byte={ex.BytePositionInLine}");
            await SignOutAsync();
            return "Authentication response could not be read. Check the TickX and connector versions.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or NotSupportedException)
        { await SignOutAsync(); return "Authentication service unavailable. Restore the connector and retry."; }
    }

    private static HttpRequestMessage Authorized(HttpMethod method, string path)
    {
        var request = new HttpRequestMessage(method, path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _token);
        return request;
    }

    internal static async Task<bool> SignOutAsync()
    {
        bool confirmed = _token is null;
        try
        {
            if (_token is not null)
            {
                using var request = Authorized(HttpMethod.Post, "/auth/logout");
                using var response = await Http.SendAsync(request);
                confirmed = response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.Unauthorized;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException) { }
        finally { _token = null; Current = null; }
        return confirmed;
    }

    // Call exactly once from the existing Application startup, instead of StartupUri.
    internal static async void Start(Application app)
    {
        app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        try
        {
            var login = new TickXLoginWindow();
            if (login.ShowDialog() != true || Current is null) { app.Shutdown(); return; }
            _workspaceStaffId = Current.StaffId;
            var shell = new MainWindow();
            app.MainWindow = shell;
            shell.AttachTickXOperator(Current);
            shell.Closed += async (_, _) =>
            {
                _closing = true; _monitor?.Stop();
                bool revoked = await SignOutAsync();
                if (!revoked) MessageBox.Show("Local credentials cleared. Server logout could not be confirmed; the session will expire according to server policy.", "TickX — sign out", MessageBoxButton.OK, MessageBoxImage.Warning);
                app.Shutdown();
            };
            shell.Show();
            _monitor = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            _monitor.Tick += async (_, _) => await ProbeAsync();
            _monitor.Start();
        }
        catch (Exception)
        {
            await SignOutAsync();
            MessageBox.Show("TickX could not start. Check the application and connector configuration.", "TickX", MessageBoxButton.OK, MessageBoxImage.Error);
            app.Shutdown(1);
        }
    }
}

internal sealed class TickXLoginWindow : Window
{
    private readonly TextBox _user = new() { Height = 34, MaxLength = 64 };
    private readonly PasswordBox _password = new() { Height = 34, MaxLength = 256 };
    private readonly Button _submit = new() { Content = "Sign in", Height = 38, IsDefault = true };
    private readonly TextBlock _status = new() { TextWrapping = TextWrapping.Wrap, MinHeight = 40 };
    private bool _busy;
    private static Brush B(string hex) => (Brush)new BrushConverter().ConvertFromString(hex)!;
    private readonly long _expectedStaffId;
    private bool _unlocked;
    internal bool ExitRequested { get; private set; }
    internal TickXLoginWindow(long expectedStaffId = 0)
    {
        _expectedStaffId = expectedStaffId;
        Title = "TickX — Staff sign in"; Width = 420; SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = B("#101927"); Foreground = B("#E7EDF5"); FontFamily = new FontFamily("Segoe UI"); FontSize = 13;
        NeoLaw.SharedUI.NeoLawWindowTheme.InstallToolTips();
        NeoLaw.SharedUI.NeoLawWindowTheme.Attach(this);
        var panel = new StackPanel { Margin = new Thickness(30) };
        Content = panel;
        panel.Children.Add(new TextBlock { Text = "TickX", FontSize = 38, FontWeight = FontWeights.SemiBold, Foreground = B("#91BBD4") });
        panel.Children.Add(new TextBlock { Text = "Payment & Receipt Management  ·  NeoLaw", Foreground = B("#92A3B9"), Margin = new Thickness(0, 0, 0, 24) });
        panel.Children.Add(new TextBlock { Text = "Username", Margin = new Thickness(0, 0, 0, 5) });
        panel.Children.Add(_user);
        panel.Children.Add(new TextBlock { Text = "Password", Margin = new Thickness(0, 14, 0, 5) });
        panel.Children.Add(_password);
        foreach (Control c in new Control[] { _user, _password }) { c.Background = B("#192B3D"); c.Foreground = B("#E7EDF5"); c.BorderBrush = B("#476077"); c.Padding = new Thickness(8, 5, 8, 5); }
        _submit.Background = B("#245C86"); _submit.Foreground = Brushes.White; _submit.BorderBrush = B("#476077"); _submit.Margin = new Thickness(0, 18, 0, 10);
        panel.Children.Add(_submit);
        _status.Foreground = B("#E6CAA0"); _status.Text = expectedStaffId > 0 ? "Session ended. Sign in as the original operator to resume; unfinished work remains in memory." : "Sign in with your NeoLaw test account."; panel.Children.Add(_status);
        panel.Children.Add(new TextBlock { Text = "TEST ONLY  ·  Edmundson & Holt, LLC", Foreground = B("#92A3B9"), FontSize = 11, Margin = new Thickness(0, 12, 0, 0) });
        if (expectedStaffId > 0)
        {
            var exit = new Button { Content = "Exit TickX…", Height = 30, Margin = new Thickness(0, 10, 0, 0) };
            panel.Children.Add(exit);
            exit.Click += (_, _) => {
                if (_busy) return;
                if (MessageBox.Show(this, "Exit the locked workspace? Unsaved edits in memory may be lost. Saved drafts and pending recovery files are retained. Do not enter a replacement payment until any pending posting is resolved.", "TickX", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
                ExitRequested = true; DialogResult = false;
            };
        }
        _submit.Click += async (_, _) => await SubmitAsync();
        Loaded += (_, _) => _user.Focus();
        Closing += (_, e) => { if (_busy || (_expectedStaffId > 0 && !_unlocked && !ExitRequested)) e.Cancel = true; };
    }
    private async Task SubmitAsync()
    {
        if (_busy) return;
        string user = _user.Text.Trim(); string password = _password.Password; _password.Clear();
        if (user.Length == 0 || password.Length == 0) { _status.Text = "Enter username and password."; _password.Focus(); return; }
        _busy = true; _submit.IsEnabled = _user.IsEnabled = _password.IsEnabled = false; _status.Text = "Signing in…";
        string? error;
        try { error = await TickXLogin.SignInAsync(user, password, _expectedStaffId); }
        finally { password = string.Empty; _busy = false; _submit.IsEnabled = _user.IsEnabled = _password.IsEnabled = true; }
        if (error is null) { _unlocked = true; DialogResult = true; return; }
        _status.Text = error; _password.Focus();
    }
}

public partial class MainWindow
{
    internal void AttachTickXOperator(TickXLogin.Session session)
    {
        Title = "TickX — NeoLaw";
        TickXOperatorText.Text = session.DisplayName;
        TickXOperatorText.ToolTip = $"Staff ID {session.StaffId} · {string.Join(", ", session.Roles)} · session expires {session.ExpiresAt.ToLocalTime():g}";
    }
    private void TickXSignOut_Click(object sender, RoutedEventArgs e)
    {
        if (MessageBox.Show(this, "Sign out and close TickX? Any unfinished receipt will follow the existing draft-save and recovery procedure. Saved drafts remain associated with the authenticated operator.", "TickX", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Close(); // Existing Closing handler owns draft/posting safety; logout occurs only after Closed.
    }
}
