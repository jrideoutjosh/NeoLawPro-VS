using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NeoLaw.MetroShell;

// Test-only UI gate. Existing financial APIs are not yet authenticated.
internal static class TickXLogin
{
    private static readonly HttpClient Http = new(new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
    { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(12) };
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal sealed record Session(long StaffId, string DisplayName, long SessionId, string Workstation,
        DateTimeOffset ExpiresAt, string[] Roles, string[] Permissions);
    private sealed record LoginReply(string Token, Session Session, bool TestOnly);
    private static string? _token;
    internal static Session? Current { get; private set; }

    internal static async Task<string?> SignInAsync(string username, string password)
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
            Current = info;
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
            var shell = new MainWindow();
            app.MainWindow = shell;
            shell.AttachTickXOperator(Current);
            shell.Closed += async (_, _) =>
            {
                bool revoked = await SignOutAsync();
                if (!revoked) MessageBox.Show("Local credentials cleared. Server logout could not be confirmed; the session will expire according to server policy.", "TickX — sign out", MessageBoxButton.OK, MessageBoxImage.Warning);
                app.Shutdown();
            };
            shell.Show();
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
    internal TickXLoginWindow()
    {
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
        _status.Foreground = B("#E6CAA0"); _status.Text = "Sign in with your NeoLaw test account."; panel.Children.Add(_status);
        panel.Children.Add(new TextBlock { Text = "TEST ONLY  ·  Edmundson & Holt, LLC", Foreground = B("#92A3B9"), FontSize = 11, Margin = new Thickness(0, 12, 0, 0) });
        _submit.Click += async (_, _) => await SubmitAsync();
        Loaded += (_, _) => _user.Focus();
        Closing += (_, e) => { if (_busy) e.Cancel = true; };
    }
    private async Task SubmitAsync()
    {
        if (_busy) return;
        string user = _user.Text.Trim(); string password = _password.Password; _password.Clear();
        if (user.Length == 0 || password.Length == 0) { _status.Text = "Enter username and password."; _password.Focus(); return; }
        _busy = true; _submit.IsEnabled = _user.IsEnabled = _password.IsEnabled = false; _status.Text = "Signing in…";
        string? error;
        try { error = await TickXLogin.SignInAsync(user, password); }
        finally { password = string.Empty; _busy = false; _submit.IsEnabled = _user.IsEnabled = _password.IsEnabled = true; }
        if (error is null) { DialogResult = true; return; }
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
        if (MessageBox.Show(this, "Sign out and close TickX? Any unfinished receipt will follow the existing draft-save and recovery procedure. Drafts are still workstation-owned in this test release.", "TickX", MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes)
            Close(); // Existing Closing handler owns draft/posting safety; logout occurs only after Closed.
    }
}
