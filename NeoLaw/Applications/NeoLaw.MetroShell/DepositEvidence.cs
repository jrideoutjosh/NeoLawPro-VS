using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace NeoLaw.MetroShell;

internal sealed record DepositCashCount(decimal Currency, decimal Coins, DateTimeOffset VerifiedAt, string WorkstationUser, string? VerifiedBy = null);
internal sealed record DepositAck(long DocumentId, string Filename, string MediaType, int Size, string Sha256, DateTimeOffset UploadedAt, string WorkstationUser, string? UploadedBy = null)
{
    public string Label => $"{Filename} · {Size:N0} bytes · {UploadedAt.ToLocalTime():g} · Uploaded by {UploadedBy ?? "—"}";
}
internal sealed record DepositEvidenceState(long GroupId, Guid RequestKey, bool TestOnly, DepositCashCount? CashCount, DepositAck[] Documents);
internal static class DepositEvidence
{
    private static readonly HttpClient Http = new(TickXLogin.CreateProtectedHandler()) { BaseAddress = new Uri("http://127.0.0.1:8765"), Timeout = TimeSpan.FromSeconds(60) };
    private static string Owner => TickXLogin.DraftScope;
    private static string PathFor(DepositDocument doc) => $"/pos/deposits/{doc.GroupId}";
    private static DepositEvidenceState Validate(DepositDocument doc, DepositEvidenceState? state)
    {
        if (state is null || !state.TestOnly || state.GroupId != doc.GroupId || state.RequestKey != doc.RequestKey || state.Documents is null) throw new InvalidDataException("Evidence identity mismatch.");
        if (state.CashCount is { } c && (c.Currency < 0 || c.Coins < 0 || c.Currency != decimal.Truncate(c.Currency) || c.Coins != decimal.Round(c.Coins, 2) || c.Currency + c.Coins != doc.CashTotal)) throw new InvalidDataException("Stored cash count mismatch.");
        return state;
    }
    internal static async Task<DepositEvidenceState> Load(DepositDocument doc) => Validate(doc, await Http.GetFromJsonAsync<DepositEvidenceState>(PathFor(doc) + "/evidence"));
    private static async Task<DepositEvidenceState> Post(DepositDocument doc, string suffix, object body)
    {
        using var response = await Http.PostAsJsonAsync(PathFor(doc) + suffix, body); response.EnsureSuccessStatusCode();
        return Validate(doc, await response.Content.ReadFromJsonAsync<DepositEvidenceState>());
    }
    internal static Task<DepositEvidenceState> SaveCount(DepositDocument doc, decimal currency, decimal coins) => Post(doc, "/cash-count", new { doc.RequestKey, currency, coins, workstationUser = Owner });
    internal static void Show(Window owner, DepositDocument doc)
    {
        doc.Validate();
        var win = new Window { Owner = owner, Title = doc.GroupLabel + " · Bank acknowledgment · TEST ONLY", Width = 740, Height = 460, WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Brushes.White, Foreground = Brushes.Black };
        var panel = new DockPanel { Margin = new Thickness(12) }; var top = new StackPanel(); DockPanel.SetDock(top, Dock.Top); panel.Children.Add(top);
        top.Children.Add(new TextBlock { Text = $"{doc.GroupLabel} | {doc.Fund} | Prepared {doc.Total:C2}\nAttachments are evidence only; bank acceptance and reconciliation are not confirmed.", TextWrapping = TextWrapping.Wrap });
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 8) }; top.Children.Add(buttons);
        Button Btn(string label) { var b = new Button { Content = label, Padding = new Thickness(10, 5, 10, 5), Margin = new Thickness(0, 0, 8, 0) }; buttons.Children.Add(b); return b; }
        var refresh = Btn("Refresh"); var attach = Btn("Attach bank receipt…"); var save = Btn("Save original…"); var close = Btn("Close");
        var status = new TextBlock { TextWrapping = TextWrapping.Wrap }; top.Children.Add(status);
        var list = new ListBox { DisplayMemberPath = "Label" }; panel.Children.Add(list); win.Content = panel;
        bool busy = false, loaded = false;
        void Enable() { refresh.IsEnabled = !busy; attach.IsEnabled = !busy && loaded; save.IsEnabled = !busy && loaded && list.SelectedItem is DepositAck; close.IsEnabled = !busy; }
        void Apply(DepositEvidenceState state) { list.ItemsSource = state.Documents; loaded = true; status.Text = $"{state.Documents.Length} stored document(s). " + (state.CashCount is null ? "Cash count not saved." : "Cash count recorded · Verified by " + (state.CashCount.VerifiedBy ?? "—") + "."); }
        async Task Run(Func<Task> work) { if (busy) return; busy = true; Enable(); try { await work(); } catch (Exception ex) { loaded = false; status.Text = "Operation not confirmed. Refresh before retrying. " + ex.GetType().Name; } finally { busy = false; Enable(); } }
        list.SelectionChanged += (_, _) => Enable(); win.Closing += (_, e) => { if (busy) e.Cancel = true; }; close.Click += (_, _) => win.Close();
        refresh.Click += async (_, _) => await Run(async () => Apply(await Load(doc)));
        attach.Click += async (_, _) => await Run(async () => {
            var dialog = new OpenFileDialog { Filter = "Bank receipt (*.pdf;*.png;*.jpg;*.jpeg)|*.pdf;*.png;*.jpg;*.jpeg", CheckFileExists = true, Multiselect = false }; if (dialog.ShowDialog(win) != true) return;
            string file = dialog.FileName; string media = System.IO.Path.GetExtension(file).ToLowerInvariant() switch { ".pdf" => "application/pdf", ".png" => "image/png", ".jpg" or ".jpeg" => "image/jpeg", _ => throw new InvalidDataException("Unsupported file") };
            if (MessageBox.Show(win, $"Attach {System.IO.Path.GetFileName(file)} to {doc.GroupLabel}? The original will be retained and cannot be deleted in this release.", "Confirm deposit attachment", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            await using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read); if (stream.Length is < 1 or > 10485760) throw new InvalidDataException("File must be 1 byte to 10 MiB");
            var bytes = new byte[(int)stream.Length]; await stream.ReadExactlyAsync(bytes); if (stream.ReadByte() != -1) throw new InvalidDataException("File changed");
            var hash = Convert.ToHexString(SHA256.HashData(bytes)); var state = await Post(doc, "/acknowledgments", new { doc.RequestKey, filename = System.IO.Path.GetFileName(file), mediaType = media, content = bytes, workstationUser = Owner });
            if (!state.Documents.Any(d => string.Equals(d.Sha256, hash, StringComparison.OrdinalIgnoreCase) && d.Size == bytes.Length)) throw new InvalidDataException("Attachment not confirmed"); Apply(state);
        });
        save.Click += async (_, _) => await Run(async () => {
            if (list.SelectedItem is not DepositAck item) return;
            if (item.DocumentId <= 0 || item.Size is < 1 or > 10485760) throw new InvalidDataException("Invalid attachment metadata");
            var bytes = await Http.GetByteArrayAsync(PathFor(doc) + $"/acknowledgments/{item.DocumentId}"); if (bytes.Length != item.Size || !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), item.Sha256, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("Document integrity mismatch");
            var ext = item.MediaType switch { "application/pdf" => ".pdf", "image/png" => ".png", "image/jpeg" => ".jpg", _ => throw new InvalidDataException("Invalid file type") };
            var dialog = new SaveFileDialog { FileName = $"{doc.GroupLabel}-bank-{item.DocumentId}{ext}", DefaultExt = ext, Filter = $"Original document (*{ext})|*{ext}", OverwritePrompt = true };
            if (dialog.ShowDialog(win) != true) return; await File.WriteAllBytesAsync(dialog.FileName, bytes); status.Text = "Original saved; SHA-256 verified. No file opened automatically.";
        });
        win.Loaded += async (_, _) => await Run(async () => Apply(await Load(doc))); Enable(); NeoLaw.SharedUI.NeoLawWindowTheme.Attach(win); win.ShowDialog();
    }
}
