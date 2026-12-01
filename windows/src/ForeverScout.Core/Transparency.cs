using System.Globalization;
using System.Text;

namespace ForeverScout.Core;

/// <summary>
/// Lokal logg över allt som skickats: %APPDATA%\ForeverScout\uploads.log, en rad per anrop:
/// tid (UTC) · typ · storlek (byte före gzip) · sha256 · svar. Inga sökvägar eller kontonamn.
/// </summary>
public static class UploadLog
{
    public static string PathFor => Path.Combine(SafeFs.AppDataDir, "uploads.log");
    private static readonly object Lock = new();
    private const long MaxBytes = 1024 * 1024; // roteras till uploads.log.1 vid 1 MB

    public static void Append(string kind, long bytes, string sha256, string response)
    {
        var line = string.Join('\t',
            DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture),
            kind, bytes.ToString(CultureInfo.InvariantCulture), sha256, response.Replace('\t', ' ').Replace('\n', ' ')) + Environment.NewLine;
        lock (Lock)
        {
            try
            {
                if (SafeFs.FileExists(PathFor) && SafeFs.Stat(PathFor) is { } st && st.Length > MaxBytes)
                {
                    SafeFs.DeleteFile(PathFor + ".1");
                    SafeFs.MoveFile(PathFor, PathFor + ".1");
                }
                if (!SafeFs.FileExists(PathFor))
                    SafeFs.AppendText(PathFor, "# Forever Scout uploads.log – time(UTC)\ttype\tbytes(before gzip)\tsha256\tresponse" + Environment.NewLine);
                SafeFs.AppendText(PathFor, line);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (SafeFsException) { }
        }
    }
}

/// <summary>"Visa vad som skickas": exakt vad nästa (eller senaste) uppladdning innehåller, läsbart.</summary>
public static class UploadPreview
{
    public static string Build(ApiClient api, GameDir? dir, Settings settings)
    {
        var sv = Strings.IsSv;
        var sb = new StringBuilder();
        void Line(string s = "") => sb.Append(s).Append("\r\n");
        Line(sv ? "Forever Scout skickar bara det här – inget annat om din dator, ditt konto eller dina filer."
                : "Forever Scout sends only this – nothing else about your computer, your account or your files.");
        var scheme = api.BaseUri.Scheme.ToUpperInvariant();
        Line(sv ? $"Mottagare: {api.BaseUri.Host} ({scheme})." : $"Recipient: {api.BaseUri.Host} ({scheme}).");
        Line(sv ? $"Rubriker: User-Agent: {ApiClient.UserAgent} · Authorization: Bearer <din nyckel> · Content-Type · Content-Encoding: gzip"
                : $"Headers: User-Agent: {ApiClient.UserAgent} · Authorization: Bearer <your key> · Content-Type · Content-Encoding: gzip");
        Line();
        if (dir is null) { Line(Strings.S("game.none")); return sb.ToString(); }

        var files = WowLocator.SavedVariableFiles(dir);
        if (files.Count == 0) Line(sv ? "Ingen ForeverScout.lua hittades än – spela en stund (eller skriv /scout sync)." : "No ForeverScout.lua found yet – play for a while (or type /scout sync).");
        int i = 0;
        foreach (var f in files)
        {
            i++;
            byte[] bytes;
            try { bytes = SafeFs.ReadAllBytes(f); }
            catch (Exception ex) when (ex is IOException or SafeFsException or ScoutException) { Line(Strings.Error(ex)); continue; }
            var sha = ApiClient.Sha256Hex(bytes);
            var key = Privacy.FileKey(f);
            bool same = settings.UploadedSha.TryGetValue(key, out var prev) && prev == sha;
            var peek = Uploader.Peek(bytes);
            Line(new string('=', 78));
            Line(sv ? $"Fil {i} (konto {i} – kontots namn skickas inte): POST {api.BaseUri.Host}/api/bidrag/ladda-upp"
                    : $"File {i} (account {i} – the account name is not sent): POST {api.BaseUri.Host}/api/bidrag/ladda-upp");
            Line(sv ? $"Status: {(same ? "senast skickat (oförändrat sedan dess – skickas inte igen)" : "skickas vid nästa uppladdning")}"
                    : $"Status: {(same ? "last sent (unchanged since – will not be sent again)" : "will be sent at the next upload")}");
            Line(sv ? $"Kontroll: {(peek.Complete ? (peek.OnlyOurs ? "OK – bara ForeverScoutDB" : "VÄGRAS – innehåller annat än ForeverScoutDB") : "ofullständig – väntar på att spelet skrivit klart")}"
                    : $"Check: {(peek.Complete ? (peek.OnlyOurs ? "OK – ForeverScoutDB only" : "REFUSED – contains more than ForeverScoutDB") : "incomplete – waiting for the game to finish writing")}");
            Line(sv ? $"Storlek {bytes.Length:N0} byte (före gzip), sha256 {sha}" : $"Size {bytes.Length:N0} bytes (before gzip), sha256 {sha}");
            Line(new string('-', 78));
            Line(Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n").Replace("\n", "\r\n")); // exakt innehåll; radslut bara för visning
        }

        if (settings.UploadHotfix)
            foreach (var f in WowLocator.HotfixFiles(dir))
            {
                try
                {
                    var bytes = SafeFs.ReadAllBytes(f);
                    var sha = ApiClient.Sha256Hex(bytes);
                    bool same = settings.HotfixSha.TryGetValue(Privacy.FileKey(f), out var prev) && prev == sha;
                    Line(new string('=', 78));
                    Line(sv ? $"Hotfix-cache (binär, spelets egen fil): POST {api.BaseUri.Host}/api/bidrag/hotfix – {bytes.Length:N0} byte, sha256 {sha} – {(same ? "redan skickad" : "skickas")}"
                            : $"Hotfix cache (binary, the game's own file): POST {api.BaseUri.Host}/api/bidrag/hotfix – {bytes.Length:N0} bytes, sha256 {sha} – {(same ? "already sent" : "will be sent")}");
                }
                catch (Exception ex) when (ex is IOException or SafeFsException or ScoutException) { Line(Strings.Error(ex)); }
            }

        // 1.0.14: spelets varelsecache
        Line(new string('=', 78));
        if (!settings.UploadCreatureCache)
            Line(sv ? "Varelsecache: skickas inte (Inställningar → \"Skicka varelsecachen\" är av). creaturecache.wdb läses inte."
                    : "Creature cache: not sent (Settings → \"Send the creature cache\" is off). creaturecache.wdb is not read.");
        else
        {
            var found = WowLocator.CreatureCacheFiles(dir);
            if (found.Count == 0) Line(sv ? "Varelsecache: ingen creaturecache.wdb hittades (Cache\\WDB)." : "Creature cache: no creaturecache.wdb found (Cache\\WDB).");
            foreach (var f in found)
            {
                try
                {
                    var bytes = SafeFs.ReadAllBytes(f);
                    var sha = ApiClient.Sha256Hex(bytes);
                    bool same = settings.CreatureCacheSha.TryGetValue(Privacy.FileKey(f), out var prev) && prev == sha;
                    Line(sv ? $"Varelsecache (binär, spelets egen fil – bara NPC:ers namn, titel, typ och modell, inga personuppgifter): POST {api.BaseUri.Host}/api/bidrag/varelser – {bytes.Length:N0} byte (före gzip), sha256 {sha} – {(same ? "redan skickad" : "skickas")}"
                            : $"Creature cache (binary, the game's own file – only NPC names, titles, types and models, no personal data): POST {api.BaseUri.Host}/api/bidrag/varelser – {bytes.Length:N0} bytes (before gzip), sha256 {sha} – {(same ? "already sent" : "will be sent")}");
                }
                catch (Exception ex) when (ex is IOException or SafeFsException or ScoutException) { Line(Strings.Error(ex)); }
            }
        }

        // 1.0.15: bilder tagna med /scout bild
        Line(new string('=', 78));
        if (!settings.UploadShots)
            Line(sv ? "Bilder: skickas inte (Inställningar → \"Ladda upp bilder tagna med /scout bild\" är av). Screenshots läses inte."
                    : "Pictures: not sent (Settings → \"Upload pictures taken with /scout shot\" is off). Screenshots is not read.");
        else
        {
            var waiting = settings.Shots.Where(p => p.Value.Pending).OrderBy(p => p.Value.T).ToList();
            Line(sv ? $"Bilder tagna med /scout bild: POST {api.BaseUri.Host}/api/bidrag/bild – {waiting.Count:N0} väntar. Bara den skärmbild (Screenshots\\WoWScrnShot_…) vars tid stämmer med en post i addonens fil läses; den förminskas (högst {Shots.MaxWidth} px, JPEG, utan metadata) och skickas med postens uppgifter och originalfilens sha256. Övriga skärmbilder öppnas aldrig."
                    : $"Pictures taken with /scout shot: POST {api.BaseUri.Host}/api/bidrag/bild – {waiting.Count:N0} waiting. Only the screenshot (Screenshots\\WoWScrnShot_…) whose time matches an entry in the addon's file is read; it is scaled down (at most {Shots.MaxWidth} px, JPEG, no metadata) and sent with the entry's details and the sha256 of the original file. Other screenshots are never opened.");
            foreach (var (code, st) in waiting.Take(20))
                Line("  " + st.MetaJson(code, sv ? "<sha256 av originalfilen>" : "<sha256 of the original file>"));
        }

        Line(new string('=', 78));
        if (!settings.ShareAuctionPrices)
            Line(sv ? "Auktionspriser: delas inte (Inställningar → \"Dela auktionspriser\" är av). Auctionator.lua och Auc-Stat-Simple.lua läses inte."
                    : "Auction prices: not shared (Settings → \"Share auction prices\" is off). Auctionator.lua and Auc-Stat-Simple.lua are not read.");
        else
        {
            var today = AuctionData.Today(TimeZoneInfo.Local);
            var found = WowLocator.AuctionFiles(dir);
            if (found.Count == 0) Line(sv ? "Auktionspriser: ingen Auctionator.lua eller Auc-Stat-Simple.lua hittades." : "Auction prices: no Auctionator.lua or Auc-Stat-Simple.lua found.");
            foreach (var (f, reader) in found)
            {
                try
                {
                    var bytes = SafeFs.ReadAllBytes(f);
                    var key = Privacy.FileKey(f);
                    var read = reader.Read(bytes, SafeFs.Stat(f)?.LastWriteUtc ?? DateTime.UtcNow, TimeZoneInfo.Local);
                    DateOnly? mark = settings.AuctionDay.TryGetValue(key, out var w) && DateOnly.TryParse(w, CultureInfo.InvariantCulture, out var wd) ? wd : null;
                    var rows = AuctionData.Select(read.Rows, mark, today);
                    Line(sv ? $"Auktionspriser ur {reader.FileName}: POST {api.BaseUri.Host}/api/bidrag/auktioner – {rows.Count:N0} rader skickas (bara föremål, realm, fraktion, dag, lägsta pris per styck i koppar, antal). Filen själv skickas inte."
                            : $"Auction prices from {reader.FileName}: POST {api.BaseUri.Host}/api/bidrag/auktioner – {rows.Count:N0} rows will be sent (only item, realm, faction, day, lowest price per unit in copper, quantity). The file itself is not sent.");
                    if (!read.Complete) Line(sv ? "Filen är ofullständig – väntar på att spelet skrivit klart." : "The file is incomplete – waiting for the game to finish writing.");
                    var sample = AuctionData.Payload(reader.Source, rows.Take(20).ToList());
                    Line(Encoding.UTF8.GetString(sample) + (rows.Count > 20 ? (sv ? $"  (+ {rows.Count - 20:N0} rader till)" : $"  (+ {rows.Count - 20:N0} more rows)") : ""));
                }
                catch (Exception ex) when (ex is IOException or SafeFsException or ScoutException) { Line(Strings.Error(ex)); }
            }
        }

        // 1.0.20: priser från handelschatten (Forever Marketplace). Filen visas aldrig – den innehåller spelarnamn och
        // meddelanden – bara exakt de rader som skickas.
        // 1.0.21: plus annonsraderna (activity) – köper, säljer, byten och tjänster – i samma anrop.
        Line(new string('=', 78));
        if (!settings.TradeOn || !SafeFs.TradeFilesAllowed)
            Line(sv ? $"Priser från handelschatten: delas inte (Inställningar → \"Dela priser och annonser från handelschatten\" är av{(settings.ShareTradePrices ? " eller avstängt av guiden" : "")}). {TradePrices.FileName} läses inte."
                    : $"Trade chat prices: not shared (Settings → \"Share prices and listings from trade chat\" is off{(settings.ShareTradePrices ? " or switched off by the guide" : "")}). {TradePrices.FileName} is not read.");
        else
        {
            var found = WowLocator.TradeFiles(dir);
            if (found.Count == 0) Line(sv ? $"Priser från handelschatten: ingen {TradePrices.FileName} hittades (Forever Marketplace har inte sparat något än)."
                                          : $"Trade chat prices: no {TradePrices.FileName} found (Forever Marketplace has not saved anything yet).");
            var addon = TradePrices.AddonVersion(MarketplaceInstaller.InstalledVersion(dir));
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            foreach (var f in found)
            {
                try
                {
                    var read = TradePrices.Read(SafeFs.ReadAllBytes(f));
                    var rows = TradePrices.Select(read.Rows, TradePrices.Mark(settings, Privacy.FileKey(f)), now);
                    var acts = TradeActivity.Select(read.Activity, TradeActivity.Mark(settings, Privacy.FileKey(f)), now, settings.TradeActivitySent.GetValueOrDefault(Privacy.FileKey(f))); // 1.0.21
                    Line(sv ? $"Priser från handelschatten ur {TradePrices.FileName}: POST {api.BaseUri.Host}/api/bidrag/handel – {rows.Count:N0} rader skickas (bara föremål, sälj/köp, pris per styck i koppar, tid, fraktion och regeluppsättning). Ur filen läses bara prislistan och den namnlösa annonsloggen – aldrig namn eller meddelanden. Filen själv skickas inte."
                            : $"Trade chat prices from {TradePrices.FileName}: POST {api.BaseUri.Host}/api/bidrag/handel – {rows.Count:N0} rows will be sent (only item, sell/buy, price per unit in copper, time, faction and ruleset). Only the price list and the nameless listing log are read from the file – never names or messages. The file itself is not sent.");
                    if (!read.Complete) Line(sv ? "Filen är ofullständig – väntar på att spelet skrivit klart." : "The file is incomplete – waiting for the game to finish writing.");
                    // 1.0.21: vad som annonseras – samma anrop, fältet "activity".
                    Line(sv ? $"Annonser från handelschatten ur {TradePrices.FileName} (samma anrop, fältet \"activity\"): {acts.Count:N0} rader skickas – vad som annonseras: köper, säljer, byten och tjänster. Per rad bara [tid, typ (S säljer, B köper, T byte, O tjänst erbjuds, R tjänst efterfrågas), föremål, antal, pris i koppar, vad priset gäller, yrke/tjänst ur en fast lista, recept, önskat föremål, vems material, fraktion, regeluppsättning]. Aldrig namn, meddelanden eller fritext."
                            : $"Trade chat listings from {TradePrices.FileName} (same request, field \"activity\"): {acts.Count:N0} rows will be sent – what is listed: buying, selling, trades and services. Per row only [time, kind (S selling, B buying, T trade, O service offered, R service wanted), item, quantity, price in copper, what the price is for, profession/service from a fixed list, recipe, wanted item, whose materials, faction, ruleset]. Never names, messages or free text.");
                    var sample = TradePrices.Payload(addon, rows.Take(20).ToList(), acts.Take(20).ToList());
                    Line(Encoding.UTF8.GetString(sample) + (rows.Count > 20 ? (sv ? $"  (+ {rows.Count - 20:N0} rader till)" : $"  (+ {rows.Count - 20:N0} more rows)") : "")
                        + (acts.Count > 20 ? (sv ? $"  (+ {acts.Count - 20:N0} annonsrader till)" : $"  (+ {acts.Count - 20:N0} more listing rows)") : ""));
                }
                catch (Exception ex) when (ex is IOException or SafeFsException or ScoutException) { Line(Strings.Error(ex)); }
            }
        }
        return sb.ToString();
    }
}
