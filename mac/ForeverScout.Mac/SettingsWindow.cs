using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using ForeverScout.Core;
using static ForeverScout.Mac.Texts;

namespace ForeverScout.Mac;

/// <summary>Inställningar: WoW-katalog, språk, inloggning, uppladdning, stäng-frågan, logg och koppla från.</summary>
internal sealed class SettingsWindow : Window
{
    private readonly Settings _settings;
    private readonly TextBox _dir = Look.Input();
    private readonly ComboBox _found = new() { MinWidth = 200, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly ComboBox _lang = new() { Width = 220 };
    private readonly CheckBox _autostart = Check(T("set.autostart"));
    private readonly CheckBox _autoupload = Check(T("set.autoupload"));
    private readonly CheckBox _hotfix = Check(T("set.hotfix"));
    private readonly CheckBox _creatures = Check(T("set.creaturecache")); // 1.0.14: varelsecachen
    private readonly CheckBox _shots = Check(T("set.shots")); // 1.0.17: bilder tagna med /scout bild
    private readonly CheckBox _shotClean = Check(T("set.shotclean")); // 1.0.19: skickade bilder tas bort (av som standard)
    private readonly CheckBox _dock = Check(T("set.dock")); // 1.0.19: macOS – ikon i Dock (på som standard)
    private readonly CheckBox _auction = Check(T("set.auction"));
    private readonly CheckBox _marketplace = Check(T("set.marketplace")); // 1.0.20: på som standard
    // 1.0.20: på som standard. Lång text – radbryts i stället för att göra fönstret bredare.
    private readonly CheckBox _trade = new()
    {
        Content = new TextBlock { Text = T("set.trade"), TextWrapping = TextWrapping.Wrap, MaxWidth = 540 },
        Foreground = Look.B(Look.Text), FontSize = 14,
    };
    private readonly CheckBox _beta = Check(T("set.beta"));
    private readonly CheckBox _askClose = Check(T("set.askclose"));
    private readonly TextBlock _error = Look.Label("", 13, Look.Err);

    /// <summary>True när användaren sparade.</summary>
    public bool Saved { get; private set; }
    public bool Unlinked { get; private set; }

    /// <param name="linkWithBrowser">"Logga in med webbläsaren" (ScoutController.LinkWithBrowser); null = ingen sådan knapp.</param>
    /// <param name="marketplaceVersion">1.0.20: installerad Forever Marketplace (null = saknas eller ingen spelkatalog).</param>
    public SettingsWindow(Settings settings, bool pickDir, Func<Window, Task<Contributor?>>? linkWithBrowser = null, string? marketplaceVersion = null)
    {
        _settings = settings;
        Look.StyleWindow(this, T("set.title"), 640, null);
        CanResize = false;

        var flow = new StackPanel { Spacing = 8, Margin = new Thickness(24) };
        flow.Children.Add(Look.Heading(T("set.title"), 22));

        // WoW-katalog
        flow.Children.Add(Look.Label(T("set.gamedir"), 13, Look.Muted));
        flow.Children.Add(_dir);
        var browse = Look.QuietButton(T("set.browse"));
        var find = Look.QuietButton(T("set.find"));
        var dirRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto,Auto"), ColumnSpacing = 8 };
        dirRow.Children.Add(_found);
        Grid.SetColumn(browse, 1);
        dirRow.Children.Add(browse);
        Grid.SetColumn(find, 2);
        dirRow.Children.Add(find);
        flow.Children.Add(dirRow);

        flow.Children.Add(Spacer());
        flow.Children.Add(Look.Label(T("set.lang"), 13, Look.Muted));
        _lang.ItemsSource = new[] { T("set.lang.auto"), T("lang.sv"), T("lang.en") };
        _lang.SelectedIndex = settings.Language switch { "sv" => 1, "en" => 2, _ => 0 };
        flow.Children.Add(_lang);

        flow.Children.Add(Spacer());
        flow.Children.Add(_autoupload);
        flow.Children.Add(_hotfix);
        flow.Children.Add(_creatures);
        var creaturesHint = Look.Label(T("set.creaturecache.hint"), 12, Look.Muted);
        creaturesHint.MaxWidth = 520;
        creaturesHint.Margin = new Thickness(28, 0, 0, 4);
        flow.Children.Add(creaturesHint);
        flow.Children.Add(_shots);
        var shotsHint = Look.Label(T("set.shots.hint"), 12, Look.Muted);
        shotsHint.MaxWidth = 520;
        shotsHint.Margin = new Thickness(28, 0, 0, 4);
        flow.Children.Add(shotsHint);
        _shotClean.Margin = new Thickness(28, 0, 0, 0);
        flow.Children.Add(_shotClean);
        var cleanHint = Look.Label(T("set.shotclean.hint"), 12, Look.Muted);
        cleanHint.MaxWidth = 500;
        cleanHint.Margin = new Thickness(56, 0, 0, 4);
        flow.Children.Add(cleanHint);
        flow.Children.Add(_auction);
        flow.Children.Add(_beta); // 1.0.13: beta-kanalen för testare
        var auctionHint = Look.Label(T("set.auction.hint"), 12, Look.Muted);
        auctionHint.MaxWidth = 520;
        auctionHint.Margin = new Thickness(28, 0, 0, 4);
        flow.Children.Add(auctionHint);
        // 1.0.20: Forever Marketplace och priser från handelschatten
        flow.Children.Add(_marketplace);
        var marketplaceHint = Look.Label(T("set.marketplace.hint") + " " + (marketplaceVersion is { } mv ? TF("set.marketplace.installed", mv) : T("set.marketplace.none")), 12, Look.Muted);
        marketplaceHint.MaxWidth = 520;
        marketplaceHint.Margin = new Thickness(28, 0, 0, 4);
        flow.Children.Add(marketplaceHint);
        flow.Children.Add(_trade);
        var tradeHint = Look.Label(T("set.trade.hint"), 12, Look.Muted);
        tradeHint.MaxWidth = 520;
        tradeHint.Margin = new Thickness(28, 0, 0, 4);
        flow.Children.Add(tradeHint);
        flow.Children.Add(_autostart);
        if (OperatingSystem.IsMacOS())
        {
            flow.Children.Add(_dock);
            var dockHint = Look.Label(T("set.dock.hint"), 12, Look.Muted);
            dockHint.MaxWidth = 520;
            dockHint.Margin = new Thickness(28, 0, 0, 4);
            flow.Children.Add(dockHint);
        }
        flow.Children.Add(_askClose);

        var openLog = Look.QuietButton(T("set.openlog"));
        openLog.Click += (_, _) =>
        {
            try { if (!SafeFs.FileExists(UploadLog.PathFor)) UploadLog.Append("info", 0, "-", "log created"); SafeFs.OpenWithShell(UploadLog.PathFor); }
            catch (Exception ex) when (ex is SafeFsException or IOException or System.ComponentModel.Win32Exception) { _error.Text = Strings.Error(ex); }
        };
        flow.Children.Add(openLog);

        var who = settings.ContributorName;
        if (who != null || linkWithBrowser != null)
        {
            flow.Children.Add(Spacer());
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12 };
            var lbl = Look.Label(who is null ? "" : TF("set.account", who), 13, Look.Muted);
            lbl.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(lbl);
            // Logga in med webbläsaren först (1.0.9), sedan Koppla från.
            if (linkWithBrowser != null)
            {
                var login = Look.QuietButton(T("link.browser"));
                login.Click += async (_, _) =>
                {
                    if (await linkWithBrowser(this) is { } linked) lbl.Text = TF("set.account", linked.Name);
                };
                row.Children.Add(login);
            }
            if (who != null)
            {
                var unlink = Look.QuietButton(T("set.unlink"));
                unlink.Click += async (_, _) =>
                {
                    if (!await Dialogs.YesNo(this, T("set.unlink.confirm"))) return;
                    KeychainStore.Delete();
                    _settings.ContributorName = _settings.ContributorId = null;
                    _settings.Save();
                    Unlinked = true;
                    Saved = true;
                    Close();
                };
                row.Children.Add(unlink);
            }
            flow.Children.Add(row);
        }

        flow.Children.Add(_error);
        var save = Look.GoldButton(T("ok"));
        var cancel = Look.QuietButton(T("cancel"));
        save.IsDefault = true;
        cancel.IsCancel = true;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(cancel);
        buttons.Children.Add(save);
        flow.Children.Add(buttons);
        Content = new ScrollViewer { Content = flow };

        _autostart.IsChecked = SafeFs.AutostartEnabled;
        _autoupload.IsChecked = settings.AutoUpload;
        _hotfix.IsChecked = settings.UploadHotfix;
        _creatures.IsChecked = settings.UploadCreatureCache;
        _shots.IsChecked = settings.UploadShots;
        _shotClean.IsChecked = settings.CleanUploadedShots;
        _dock.IsChecked = settings.ShowInDock;
        _auction.IsChecked = settings.ShareAuctionPrices;
        _marketplace.IsChecked = settings.InstallMarketplace;
        _trade.IsChecked = settings.ShareTradePrices;
        _beta.IsChecked = settings.Beta;
        _askClose.IsChecked = !settings.DontAskOnClose;
        FillDirs(WowLocator.Locate());
        if (!string.IsNullOrEmpty(settings.GameDir)) _dir.Text = settings.GameDir;
        else if (_found.ItemCount > 0) _found.SelectedIndex = 0;
        _found.SelectionChanged += (_, _) => { if (_found.SelectedItem is string s) _dir.Text = s; };

        browse.Click += async (_, _) => await Browse();
        find.Click += (_, _) => { FillDirs(WowLocator.Locate()); if (_found.ItemCount > 0) _found.SelectedIndex = 0; };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();
        Opened += (_, _) =>
        {
            if (_found.ItemCount == 0 && string.IsNullOrEmpty(_dir.Text)) _error.Text = T("pick.none");
            else if (pickDir) _error.Text = T("pick.intro");
        };
    }

    private void FillDirs(List<GameDir> dirs) => _found.ItemsSource = dirs.Select(d => d.Path).ToList();

    private async Task Browse()
    {
        var picked = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = T("pick.intro"), AllowMultiple = false });
        if (picked.Count == 0 || picked[0].TryGetLocalPath() is not { } path) return;
        // Har användaren valt "World of Warcraft"-roten? Leta upp spelkatalogen i den.
        var inside = WowLocator.FindGameDirs([path]);
        _dir.Text = WowLocator.IsUsableGameDir(path) ? path : inside.FirstOrDefault()?.Path ?? path;
    }

    private void Save()
    {
        var dir = (_dir.Text ?? "").Trim();
        if (dir.Length > 0 && !WowLocator.IsUsableGameDir(dir)) { _error.Text = T("pick.invalid"); return; }
        _settings.GameDir = dir.Length > 0 ? SafeFs.Normalize(dir) : null;
        _settings.ConfirmGameDir(); // användaren har sett och sparat katalogen här (L11)
        _settings.Language = _lang.SelectedIndex switch { 1 => "sv", 2 => "en", _ => "auto" };
        _settings.AutoUpload = _autoupload.IsChecked == true;
        _settings.UploadHotfix = _hotfix.IsChecked == true;
        _settings.UploadCreatureCache = _creatures.IsChecked == true;
        _settings.UploadShots = _shots.IsChecked == true;
        _settings.CleanUploadedShots = _shotClean.IsChecked == true;
        if (OperatingSystem.IsMacOS()) _settings.ShowInDock = _dock.IsChecked == true;
        _settings.ShareAuctionPrices = _auction.IsChecked == true;
        _settings.InstallMarketplace = _marketplace.IsChecked == true;
        _settings.ShareTradePrices = _trade.IsChecked == true;
        _settings.Beta = _beta.IsChecked == true;
        _settings.DontAskOnClose = _askClose.IsChecked != true;
        try { if ((_autostart.IsChecked == true) != SafeFs.AutostartEnabled) SafeFs.SetAutostart(_autostart.IsChecked == true); }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or SafeFsException) { _error.Text = T("err.io"); return; }
        _settings.Save();
        Saved = true;
        Close();
    }

    private static CheckBox Check(string text) => new() { Content = text, Foreground = Look.B(Look.Text), FontSize = 14 };

    private static Control Spacer() => new Border { Height = 6 };
}
