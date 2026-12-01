using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ForeverScout.Core;

/// <summary>
/// 1.0.20: ett pris från handelschatten ("svarta marknaden" – pris mellan spelare, inte handlare eller auktionshuset) som
/// Forever Marketplace har sett i en annons: föremål, sälj ("S", begärt av säljare) eller köp ("B", erbjudet av köpare),
/// pris per styck i koppar, tid (unixsekunder), fraktion och regeluppsättning (null om addonen inte vet). Inget annat –
/// inga namn, inga meddelanden, inga GUID:er.
/// </summary>
public sealed record TradePriceRow(int ItemId, string Kind, long Price, long T, string? Faction, string? Ruleset);

/// <summary>
/// 1.0.21: en annons som Forever Marketplace har läst ur handelschatten, utan vem som skrev den
/// (<c>ForeverMarketplaceDB.activity</c>, ForeverMarketplace/Market/Activity.lua): tid (unixsekunder), typ ("S" säljer,
/// "B" köper, "T" byte, "O" tjänst erbjuds, "R" tjänst efterfrågas), föremål, antal, pris i koppar (0 = uttryckligen
/// gratis), vad priset gäller ("u" styck, "s" stack, "l" hela partiet), yrkes-/tjänstenyckel ur den fasta listan
/// (<see cref="TradeActivity.Crafts"/>), spell-id för receptet, föremålet som önskas vid byte, vems material ("c"
/// kundens, "k" hantverkarens), fraktion och regeluppsättning. Inget annat – inga namn, inga meddelanden, ingen fritext.
/// </summary>
public sealed record TradeActivityRow(long T, string Kind, int? ItemId, int? Quantity, long? Price, string? Unit, string? Craft,
    int? Spell, int? Want, string? Mats, string? Faction, string? Ruleset);

/// <param name="Complete">Gick filen att parsa helt? (annars skriver spelet kanske fortfarande – försök igen senare)</param>
/// <param name="Problem">Varför filen inte gav några rader (t.ex. "no-prices"), för loggen. Null = inget fel.</param>
public sealed record TradeReadResult(bool Complete, List<TradePriceRow> Rows, string? Problem = null)
{
    /// <summary>1.0.21: raderna ur <c>activity</c> (tom om fältet saknas – en addon före loggen).</summary>
    public List<TradeActivityRow> Activity { get; init; } = [];
    /// <summary>1.0.21: varför <c>activity</c> inte gick att läsa helt ("bad-activity", "too-many-activity"), för loggen. Null = inget fel (även när fältet saknas).</summary>
    public string? ActivityProblem { get; init; }
}

/// <summary>
/// 1.0.20: "Dela priser från handelschatten". Läser <c>WTF\Account\&lt;konto&gt;\SavedVariables\ForeverMarketplace.lua</c>
/// (bara när delningen är på, <see cref="SafeFs.TradeFilesAllowed"/>) och plockar ut <see cref="TradePriceRow"/>.
/// <list type="bullet">
/// <item>Ur globalen <c>ForeverMarketplaceDB</c> läses BARA fältet <c>prices</c>: föremål → lista av
/// <c>{ t = tid, p = pris, k = "S"|"B" [, f = fraktion] [, r = regeluppsättning] }</c>
/// (ForeverMarketplace/Market/PriceHistory.lua). Övriga fält (annonser, spelare, affärer, inställningar) innehåller
/// spelarnamn, GUID:er och chattmeddelanden – de läses i kasseringsläge (<see cref="LuaParser.ParseField"/>) och finns
/// aldrig i minnet som data, i loggen eller i det som skickas.</item>
/// <item>Bara rader nyare än vattenmärket (högsta tid som skickats ur samma fil) skickas, och en oförändrad fil läses
/// inte om (sha256, <see cref="Settings.TradeSha"/>).</item>
/// <item>Kroppen (<see cref="Payload"/>) innehåller exakt fälten ovan plus addonens version ur dess .toc.</item>
/// <item>1.0.21: i samma pass läses också den namnlösa annonsloggen <c>activity</c> (<see cref="TradeActivity"/>) –
/// bara dess tolv nycklar per rad; allt annat i en rad kasseras redan i parsern. Den skickas i samma anrop, med ett
/// eget vattenmärke (<see cref="Settings.TradeActivityMark"/>).</item>
/// </list>
/// </summary>
public static partial class TradePrices
{
    public const string FileName = "ForeverMarketplace.lua";
    public const string Global = "ForeverMarketplaceDB";
    public const string Field = "prices";
    /// <summary>Fältet <c>source</c> i kroppen.</summary>
    public const string Source = "forever-marketplace";
    /// <summary>Rader per anrop.</summary>
    public const int ChunkRows = 20_000;
    /// <summary>Dagar bakåt som skickas första gången (addonen räknar själv bara de senaste 30 dagarna).</summary>
    public const int MaxAgeDays = 30;
    /// <summary>Fler rader än så läses inte ur en fil (addonen sparar högst 1 500 föremål × 40 priser).</summary>
    public const int MaxRows = 200_000;
    public const int MaxRuleset = 32;

    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,31}$")]
    private static partial Regex RulesetRx();

    [GeneratedRegex(@"^[0-9][0-9A-Za-z.+-]{0,31}$")]
    private static partial Regex VersionRx();

    /// <summary>"A"/"H"/"alliance"/"horde" (skiftlägesokänsligt) → "alliance"/"horde", annars null.</summary>
    public static string? Faction(object? raw) => (raw as string)?.Trim().ToLowerInvariant() switch
    {
        "a" or "alliance" => "alliance",
        "h" or "horde" => "horde",
        _ => null,
    };

    /// <summary>Regeluppsättningen som en kort rad (bokstäver, siffror, mellanslag, . _ -), annars null.</summary>
    public static string? Ruleset(object? raw) =>
        raw is string s && s.Trim() is { Length: > 0 and <= MaxRuleset } t && RulesetRx().IsMatch(t) ? t : null;

    /// <summary>Addonens version ur .toc (t.ex. "0.5.6"), eller null om den saknas eller ser konstig ut.</summary>
    public static string? AddonVersion(string? toc) => toc is { } v && VersionRx().IsMatch(v) ? v : null;

    /// <summary>1.0.21: fälten som lämnar parsern – <c>prices</c> hel, <c>activity</c> som radlista med bara sina tolv nycklar.</summary>
    private static readonly Dictionary<string, IReadOnlySet<string>?> Wanted = new(StringComparer.Ordinal)
    {
        [Field] = null,
        [TradeActivity.Field] = TradeActivity.Keys,
    };

    /// <summary>
    /// Läser priserna – och från 1.0.21 annonsloggen – ur filens byte, i ett pass. Bara fälten <c>prices</c> och
    /// <c>activity</c> lämnar parsern, och ur raderna i <c>activity</c> bara nycklarna i <see cref="TradeActivity.Keys"/>.
    /// </summary>
    public static TradeReadResult Read(byte[] bytes)
    {
        Dictionary<string, object?> got;
        try { got = LuaParser.ParseFields(bytes, Global, Wanted); }
        catch (LuaParseException ex) { return new(false, [], "parse:" + ex.Reason); }
        var activity = TradeActivity.Rows(got.GetValueOrDefault(TradeActivity.Field), out var activityProblem);
        var read = ReadPrices(got.GetValueOrDefault(Field));
        return read with { Activity = activity, ActivityProblem = activityProblem };
    }

    private static TradeReadResult ReadPrices(object? prices)
    {
        var rows = new List<TradePriceRow>();
        if (prices is not LuaTable items) return new(true, rows, prices is null ? "no-prices" : "bad-prices");
        foreach (var item in items.Pairs)
        {
            if (AuctionData.ItemId(item.Key) is not int id || item.Value is not LuaTable list) continue;
            foreach (var o in list.Array())
            {
                if (o is not LuaTable r) continue;
                if (r.Int("t") is not long t || t <= 0 || t > 99_999_999_999L) continue;
                if (r.Int("p") is not long p || p <= 0 || p > AuctionData.MaxPrice) continue;
                var k = r.Str("k");
                if (k is not ("S" or "B")) continue;
                rows.Add(new TradePriceRow(id, k, p, t, Faction(r["f"]), Ruleset(r["r"])));
                if (rows.Count >= MaxRows) return new(true, rows, "too-many-rows");
            }
        }
        return new(true, rows);
    }

    /// <summary>
    /// Raderna som ska skickas: bara nyare än <paramref name="watermark"/> (unixsekunder), högst
    /// <see cref="MaxAgeDays"/> bakåt och aldrig mer än ett dygn fram i tiden (klockor). Sorterade, inga dubbletter.
    /// </summary>
    public static List<TradePriceRow> Select(IEnumerable<TradePriceRow> rows, long? watermark, long nowUnix)
    {
        long from = nowUnix - MaxAgeDays * 86_400L;
        if (watermark is { } w && w + 1 > from) from = w + 1;
        long to = nowUnix + 86_400L;
        return rows.Where(r => r.T >= from && r.T <= to).Distinct()
            .OrderBy(r => r.T).ThenBy(r => r.ItemId).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.Price)
            .ToList();
    }

    /// <summary>
    /// Kroppen till POST /api/bidrag/handel:
    /// <c>{"v":1,"source":"forever-marketplace","addon":"0.5.6"|null,"rows":[[id,"S"|"B",pris,tid,"alliance"|"horde"|null,regler|null],…]}</c>.
    /// 1.0.21: plus <c>"activity":[[t,y,i,q,p,u,pr,sp,w,m,f,r],…]</c> – alltid exakt tolv positioner i den ordningen,
    /// null där raden inte säger något – när det finns nya annonsrader; annars utelämnas fältet (kroppen är då som i
    /// 1.0.20). <c>rows</c> kan vara tom när bara annonsrader är nya.
    /// Exakt de här fälten – det är allt som lämnar datorn.
    /// </summary>
    public static byte[] Payload(string? addon, IReadOnlyList<TradePriceRow> rows, IReadOnlyList<TradeActivityRow>? activity = null)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("v", 1);
            w.WriteString("source", Source);
            if (AddonVersion(addon) is { } a) w.WriteString("addon", a); else w.WriteNull("addon");
            w.WriteStartArray("rows");
            foreach (var r in rows)
            {
                w.WriteStartArray();
                w.WriteNumberValue(r.ItemId);
                w.WriteStringValue(r.Kind);
                w.WriteNumberValue(r.Price);
                w.WriteNumberValue(r.T);
                if (r.Faction is { } f) w.WriteStringValue(f); else w.WriteNullValue();
                if (r.Ruleset is { } rs) w.WriteStringValue(rs); else w.WriteNullValue();
                w.WriteEndArray();
            }
            w.WriteEndArray();
            if (activity is { Count: > 0 })
            {
                w.WriteStartArray("activity"); // 1.0.21
                foreach (var act in activity) TradeActivity.Write(w, act);
                w.WriteEndArray();
            }
            w.WriteEndObject();
        }
        return ms.ToArray();
    }

    /// <summary>Vattenmärket för en fil (högsta tid som skickats), eller null.</summary>
    public static long? Mark(Settings s, string key) => s.TradeMark.TryGetValue(key, out var m) && m > 0 ? m : null;
}

/// <summary>
/// 1.0.21: annonsloggen <c>ForeverMarketplaceDB.activity</c> – vad som köps, säljs, byts och erbjuds i handelschatten,
/// utan vem som skrev det. Samma kryssruta och samma funktionsflagga som priserna (<see cref="Settings.TradeOn"/>), samma
/// fil, samma anrop. Kontraktet står i Forever Marketplaces docs/SCOUT_HANDOFF.md ("Önskat 2" och svaret 2026-11-29).
/// <list type="bullet">
/// <item>Per rad godtas BARA nycklarna i <see cref="Keys"/>, med rätt typ och värde (<see cref="Row"/>). En okänd nyckel
/// – ett namn, ett meddelande, en beskrivning – lämnar aldrig parsern (<see cref="LuaParser.ParseFields"/>).</item>
/// <item>En rad utan giltig tid eller typ kastas. En varurad (S/B/T) kräver föremål; en tjänsterad (O/R) kräver
/// yrkes-/tjänstenyckel eller föremål. Ett ogiltigt värde i en frivillig nyckel tar bara bort den nyckeln.</item>
/// <item>Eget vattenmärke per fil: bara rader nyare än den senast skickade, första gången högst
/// <see cref="MaxAgeDays"/> dagar bakåt, aldrig mer än ett dygn fram i tiden.</item>
/// </list>
/// </summary>
public static class TradeActivity
{
    public const string Field = "activity";
    /// <summary>Annonsrader per anrop (addonen sparar ungefär 2 000).</summary>
    public const int ChunkRows = 5_000;
    /// <summary>Dagar bakåt som skickas första gången (addonen sparar själv 14 dagar).</summary>
    public const int MaxAgeDays = 14;
    /// <summary>Fler rader än så läses inte ur en fil.</summary>
    public const int MaxRows = 20_000;
    /// <summary>Högsta tid addonen själv godtar (unixsekunder).</summary>
    public const long MaxTime = 4_294_967_295L;

    /// <summary>De enda nycklarna som läses ur en rad – i den ordning de skickas.</summary>
    public static readonly IReadOnlySet<string> Keys =
        new HashSet<string>(StringComparer.Ordinal) { "t", "y", "i", "q", "p", "u", "pr", "sp", "w", "m", "f", "r" };

    /// <summary>Den fasta listan av yrkes- och tjänstenycklar. Allt annat i <c>pr</c> tas bort – aldrig en beskrivning.</summary>
    public static readonly IReadOnlySet<string> Crafts = new HashSet<string>(StringComparer.Ordinal)
    {
        "Alchemy", "Blacksmithing", "Cooking", "Enchanting", "Engineering", "Leatherworking", "Mining", "Tailoring",
        "Lockpicking", "Portal", "Summon", "Boost",
    };

    private static int? Positive(LuaTable r, string key, long max = int.MaxValue) =>
        r.Int(key) is long v && v > 0 && v <= max ? (int)v : null;

    /// <summary>
    /// En rad ur filen → en rad att skicka, eller null när den ska kastas: tid eller typ saknas/är fel, eller raden har
    /// varken föremål eller (för tjänster) en nyckel ur listan.
    /// </summary>
    public static TradeActivityRow? Row(LuaTable r)
    {
        if (r.Int("t") is not long t || t <= 0 || t > MaxTime) return null;
        var y = r.Str("y");
        if (y is not ("S" or "B" or "T" or "O" or "R")) return null;
        int? item = Positive(r, "i", AuctionData.MaxItemId);
        string? craft = r.Str("pr") is { } pr && Crafts.Contains(pr) ? pr : null;
        if (y is "O" or "R" ? craft is null && item is null : item is null) return null;
        // 0 = uttryckligen gratis. Över taket (50 000 guld, som för priserna): priset tas bort, annonsen finns kvar.
        long? price = r.Int("p") is long p && p >= 0 && p <= AuctionData.MaxPrice ? p : null;
        string? unit = price is not null && r.Str("u") is "u" or "s" or "l" ? r.Str("u") : null; // utan pris säger enheten inget
        string? mats = r.Str("m") is "c" or "k" ? r.Str("m") : null;
        return new TradeActivityRow(t, y, item, Positive(r, "q"), price, unit, craft, Positive(r, "sp"),
            Positive(r, "w", AuctionData.MaxItemId), mats, TradePrices.Faction(r["f"]), TradePrices.Ruleset(r["r"]));
    }

    /// <summary>Raderna ur det som parsern gav för <c>activity</c> (null = fältet saknas: inga rader, inget fel).</summary>
    public static List<TradeActivityRow> Rows(object? activity, out string? problem)
    {
        problem = null;
        var rows = new List<TradeActivityRow>();
        if (activity is null) return rows;
        if (activity is not LuaTable list) { problem = "bad-activity"; return rows; }
        foreach (var o in list.Array())
        {
            if (o is not LuaTable r || Row(r) is not { } row) continue;
            rows.Add(row);
            if (rows.Count >= MaxRows) { problem = "too-many-activity"; break; }
        }
        return rows;
    }

    /// <summary>
    /// 1.0.22: så långt bakom vattenmärket läses raderna om. Från Forever Marketplace 0.5.9 är <c>t</c> när annonsen
    /// SADES, inte när den kom fram: en vidarebefordrad rad dateras upp till två timmar bakåt och kan alltså få en tid
    /// under vattenmärket. Tre timmar täcker det med marginal.
    /// </summary>
    public const long OverlapSeconds = 3 * 3600L;

    /// <summary>
    /// En skickad rads märke, "tid:16 hextecken" (början av SHA-256 över radens tolv värden). Sparas i
    /// <see cref="Settings.TradeActivitySent"/> för raderna i överlappet, så att de inte skickas en gång till.
    /// Raden har inga namn, och märket går inte att läsa tillbaka till en rad.
    /// </summary>
    public static string SentKey(TradeActivityRow r)
    {
        var text = string.Join("\u0001", r.T, r.Kind, r.ItemId, r.Quantity, r.Price, r.Unit, r.Craft, r.Spell, r.Want, r.Mats, r.Faction, r.Ruleset);
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text));
        return r.T.ToString(CultureInfo.InvariantCulture) + ":" + Convert.ToHexString(hash, 0, 8);
    }

    /// <summary>
    /// Märkena som ska sparas efter en skickning: de gamla och de nyss skickade, men bara för rader som ligger i
    /// överlappet bakom det nya vattenmärket (äldre rader väljs ändå aldrig igen).
    /// </summary>
    public static List<string> SentAfter(IEnumerable<string>? old, IEnumerable<TradeActivityRow> justSent, long newMark)
    {
        long from = newMark - OverlapSeconds;
        static long TimeOf(string k) => long.TryParse(k.AsSpan(0, Math.Max(0, k.IndexOf(':'))), NumberStyles.None, CultureInfo.InvariantCulture, out var t) ? t : long.MinValue;
        return (old ?? []).Concat(justSent.Select(SentKey)).Where(k => TimeOf(k) >= from).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
    }

    /// <summary>
    /// Raderna som ska skickas: nyare än <paramref name="watermark"/> (unixsekunder) minus <see cref="OverlapSeconds"/>
    /// och inte redan skickade (<paramref name="sent"/>, <see cref="SentKey"/>), högst <see cref="MaxAgeDays"/> bakåt och
    /// aldrig mer än ett dygn fram i tiden (klockor). Äldst först, inga dubbletter.
    /// </summary>
    public static List<TradeActivityRow> Select(IEnumerable<TradeActivityRow> rows, long? watermark, long nowUnix, IReadOnlyCollection<string>? sent = null)
    {
        long from = nowUnix - MaxAgeDays * 86_400L;
        if (watermark is { } w && w + 1 - OverlapSeconds > from) from = w + 1 - OverlapSeconds;
        long to = nowUnix + 86_400L;
        var done = sent is { Count: > 0 } ? new HashSet<string>(sent, StringComparer.Ordinal) : null;
        return rows.Where(r => r.T >= from && r.T <= to && (done is null || watermark is null || r.T > watermark || !done.Contains(SentKey(r)))).Distinct()
            .OrderBy(r => r.T).ThenBy(r => r.Kind, StringComparer.Ordinal).ThenBy(r => r.ItemId ?? 0)
            .ThenBy(r => r.Craft, StringComparer.Ordinal).ThenBy(r => r.Price ?? -1).ThenBy(r => r.Quantity ?? 0)
            .ThenBy(r => r.Spell ?? 0).ThenBy(r => r.Want ?? 0)
            .ToList();
    }

    /// <summary>En rad som <c>[t,y,i,q,p,u,pr,sp,w,m,f,r]</c> – alltid tolv positioner, null där raden inte säger något.</summary>
    internal static void Write(Utf8JsonWriter w, TradeActivityRow a)
    {
        void Num(long? v) { if (v is { } n) w.WriteNumberValue(n); else w.WriteNullValue(); }
        void Text(string? v) { if (v is not null) w.WriteStringValue(v); else w.WriteNullValue(); }
        w.WriteStartArray();
        w.WriteNumberValue(a.T);
        w.WriteStringValue(a.Kind);
        Num(a.ItemId);
        Num(a.Quantity);
        Num(a.Price);
        Text(a.Unit);
        Text(a.Craft);
        Num(a.Spell);
        Num(a.Want);
        Text(a.Mats);
        Text(a.Faction);
        Text(a.Ruleset);
        w.WriteEndArray();
    }

    /// <summary>Vattenmärket för en fils annonslogg (högsta tid som skickats), eller null.</summary>
    public static long? Mark(Settings s, string key) => s.TradeActivityMark.TryGetValue(key, out var m) && m > 0 ? m : null;
}

/// <summary>
/// 1.0.20: klienten installerar och uppdaterar den fristående addonen Forever Marketplace (mappen
/// <c>Interface\AddOns\ForeverMarketplace</c>) från den signerade versionsinfon (fälten <c>marketplace</c>,
/// <c>marketplaceFile</c>, <c>marketplaceSha256</c>, <c>marketplaceSig</c> – bara med <c>signatureAll</c>). Zip:en
/// kontrolleras som ForeverScouts addon: sha256 mot det signerade värdet och filsignaturen (typen "marketplace").
/// <list type="bullet">
/// <item>Installeras när den saknas och inställningen är på (<see cref="Settings.InstallMarketplace"/>, på som
/// standard) och guiden inte har stängt av funktionen (<see cref="Features.Marketplace"/>).</item>
/// <item>Uppdateras när den installerade versionen är ÄLDRE än den signerade.</item>
/// <item>Nedgraderas ALDRIG: en nyare version (t.ex. från CurseForge) lämnas orörd, och likaså en installerad kopia
/// vars version inte går att läsa.</item>
/// <item>Av-bockad: inget installeras eller uppdateras, men addonen tas aldrig bort.</item>
/// </list>
/// </summary>
public static class MarketplaceInstaller
{
    public const string Name = AddonInstaller.MarketplaceName;
    /// <summary>Största zip som hämtas (samma som ForeverScouts addon).</summary>
    public const long MaxZipBytes = 20 * 1024 * 1024;

    public enum Action
    {
        /// <summary>Inget att göra.</summary>
        None,
        /// <summary>Addonen saknas – installera den.</summary>
        Install,
        /// <summary>Den installerade versionen är äldre än den signerade – uppdatera.</summary>
        Update,
    }

    /// <param name="Done">Vad som gjordes (eller försöktes, om <paramref name="Error"/> inte är null).</param>
    public sealed record Result(Action Done, string? Previous, string? Version, Exception? Error);

    public static string? InstalledVersion(GameDir dir) => AddonInstaller.InstalledVersion(dir, Name);

    /// <summary>Finns addonmappen (oavsett om versionen går att läsa)?</summary>
    public static bool FolderExists(GameDir dir)
    {
        try { return SafeFs.DirectoryExists(AddonInstaller.TargetDir(dir, Name)); }
        catch (Exception ex) when (ex is SafeFsException or IOException or UnauthorizedAccessException) { return true; } // osäkert: rör inget
    }

    private static bool Readable(string? v) => Version.TryParse((v ?? "").Split('-', '+')[0], out _);

    /// <summary>Reglerna ovan. <paramref name="installed"/> = versionen i den installerade .toc-filen (null = ingen/oläsbar).</summary>
    public static Action Decide(Settings s, bool folderExists, string? installed, SignedRelease release)
    {
        if (!s.MarketplaceOn || release.MarketplaceFile is not { } f || !Readable(f.Version)) return Action.None;
        if (installed is null) return folderExists ? Action.None : Action.Install; // en mapp utan läsbar version rörs inte
        if (!Readable(installed)) return Action.None;
        return AddonInstaller.CompareVersions(f.Version, installed) > 0 ? Action.Update : Action.None;
    }

    /// <summary>
    /// Installerar eller uppdaterar addonen om reglerna säger det. Null = inget att göra. Ett fel kastas inte utan
    /// returneras (<see cref="Result.Error"/>) – nästa versionskontroll försöker igen. Vid en uppdatering sätts
    /// påminnelsen om /reload (<see cref="ReloadReminder.OnMarketplaceInstalled"/>).
    /// </summary>
    public static Task<Result?> UpdateAsync(ApiClient api, GameDir? dir, Settings s, SignedRelease release, CancellationToken ct = default) =>
        UpdateAsync(api, dir, s, release, s.TrustedKeys, ct);

    /// <summary>Som ovan, med nycklarna angivna (tester).</summary>
    internal static async Task<Result?> UpdateAsync(ApiClient api, GameDir? dir, Settings s, SignedRelease release, string publicKeyPem, CancellationToken ct = default)
    {
        if (dir is null) return null;
        var installed = InstalledVersion(dir);
        var action = Decide(s, FolderExists(dir), installed, release);
        if (action == Action.None) return null;
        var version = release.Marketplace;
        try
        {
            var zip = await api.DownloadReleaseFileAsync(release, ReleaseKind.Marketplace, publicKeyPem, MaxZipBytes, ct);
            var files = AddonInstaller.FromZip(zip, Name);
            // Paketet ska vara den signerade versionen – annars skulle samma "uppdatering" göras vid varje kontroll.
            if (AddonInstaller.CompareVersions(AddonInstaller.BundledVersion(files), version) != 0) throw new ScoutException(ErrorCodes.AddonInvalid);
            // Under nedladdningen kan en nyare kopia ha kommit på plats (CurseForge): kontrollera igen precis före bytet.
            var now = InstalledVersion(dir);
            if (Decide(s, FolderExists(dir), now, release) == Action.None) return null;
            AddonInstaller.Install(dir, files, Name);
            UploadLog.Append("marketplace", zip.Length, ApiClient.Sha256Hex(zip), $"ok installed {version}" + (now is null ? "" : $" (was {now})"));
            if (ReloadReminder.OnMarketplaceInstalled(s, now, version, DateTime.UtcNow))
                try { s.Save(); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or SafeFsException) { }
            return new Result(now is null ? Action.Install : Action.Update, now, version, null);
        }
        catch (Exception ex) when (ex is ScoutException or IOException or UnauthorizedAccessException)
        {
            UploadLog.Append("marketplace", 0, "", "error " + (ex is ScoutException se ? se.Code : ErrorCodes.Io));
            return new Result(action, installed, version, ex);
        }
    }
}

/// <summary>
/// 1.0.20: en gång (första körningen av 1.0.20, eller första starten för en ny spelare): en rad i lägerjournalen och en
/// bubbla om att Forever Marketplace installeras och att priser från handelschatten delas – båda på som standard – och
/// var de stängs av (Inställningar).
/// </summary>
public static class MarketplaceIntro
{
    /// <summary>True första gången (och minns det – anroparen sparar inställningarna).</summary>
    public static bool Take(Settings s)
    {
        if (s.MarketplaceIntroShown) return false;
        s.MarketplaceIntroShown = true;
        return true;
    }
}
