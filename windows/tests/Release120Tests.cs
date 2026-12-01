using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using ForeverScout.Core;

namespace ForeverScout.Tests;

/// <summary>
/// 1.0.20: Forever Marketplace – versionsinfons marketplace-fält (bara med signatureAll), installation och uppdatering
/// (aldrig nedgradering, aldrig borttagning, återställning), priser från handelschatten (bara fältet prices, aldrig namn
/// eller meddelanden – varken i kroppen eller i "Visa vad som skickas"), vattenmärket, funktionsflaggorna och
/// inställningarnas standardvärden. Plattformsoberoende.
/// </summary>
public sealed class Release120Tests : IDisposable
{
    private readonly TestSigner _signer = new();
    private readonly DirectoryInfo _tmp = TestEnv.Temp("fs-120-");
    private static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public void Dispose()
    {
        _signer.Dispose();
        SafeFs.SetGameDir(null);
        SafeFs.TradeFilesAllowed = false;
        SafeFs.AuctionFilesAllowed = false;
        SafeFs.UseAppDataDir(TestEnv.AppData);
        try { _tmp.Delete(true); } catch (IOException) { }
    }

    // ------------------------------------------------------------------ hjälp

    private const string Mp = AddonInstaller.MarketplaceName;

    /// <summary>En addon-zip som releasesteget bygger den: allt under ForeverMarketplace/.</summary>
    private static byte[] Zip(string version, bool extras = false, string? foreverToc = null)
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, string text)
            {
                using var w = new StreamWriter(z.CreateEntry(name).Open());
                w.Write(text);
            }
            // En avvikande _Forever.toc läggs först: det är den som paketets version läses ur.
            if (foreverToc != null) Add("ForeverMarketplace/ForeverMarketplace_Forever.toc", "## Version: " + foreverToc + "\n");
            Add("ForeverMarketplace/ForeverMarketplace.toc", "## Title: Forever Marketplace\n## Version: " + version + "\n## SavedVariables: ForeverMarketplaceDB\n");
            if (foreverToc is null) Add("ForeverMarketplace/ForeverMarketplace_Forever.toc", "## Version: " + version + "\n");
            Add("ForeverMarketplace/Core/Init.lua", "local _, ns = ...\n");
            if (extras)
            {
                Add("FMProbe/FMProbe.toc", "## Version: 9.9.9\n");
                Add("ForeverScout/ForeverScout.lua", "-- inte vår mapp\n");
                Add("README.txt", "fil i roten\n");
                Add("ForeverMarketplace/run.exe", "MZ");
                Add("ForeverMarketplace/../escape.lua", "x");
            }
        }
        return ms.ToArray();
    }

    /// <summary>Versionsinfo med marketplace-fälten. Filsignaturen skrivs som i scripts/scout-sign.mjs (fileMessage).</summary>
    private JsonObject Manifest(byte[]? zip, string version = "0.6.0", string kind = "marketplace", string issued = "2026-11-29T10:00:00.000Z")
    {
        var n = _signer.Release(issued);
        if (zip != null)
        {
            var sha = ApiClient.Sha256Hex(zip);
            n["marketplace"] = version;
            n["marketplaceFile"] = "ForeverMarketplace-" + version + ".zip";
            n["marketplaceSha256"] = sha;
            n["marketplaceSig"] = _signer.Sign(Encoding.UTF8.GetBytes("ForeverScout-file/v1\n" + kind + "\n" + version + "\n" + sha));
        }
        return n;
    }

    /// <summary>signed (alla fält utom signaturerna och blockedAddons, eller <paramref name="except"/> borttagna) och signatureAll.</summary>
    private JsonObject SignAll(JsonObject n, params string[] except)
    {
        n.Remove("signatureAll");
        n["signed"] = string.Join(",", n.Select(p => p.Key).Append("signed")
            .Where(k => !k.StartsWith("signature", StringComparison.Ordinal) && k != "blockedAddons" && !except.Contains(k))
            .Distinct().OrderBy(k => k, StringComparer.Ordinal));
        using var doc = JsonDocument.Parse(n.ToJsonString());
        n["signatureAll"] = _signer.Sign(Encoding.UTF8.GetBytes(ReleaseVerifier.Canonical(doc.RootElement, n["signed"]!.GetValue<string>().Split(','))));
        return n;
    }

    private SignedRelease Verified(JsonObject n) => ReleaseVerifier.Verify(n.ToJsonString(), _signer.Pem);

    private (GameDir Dir, string Sv) Game()
    {
        var game = Path.Combine(_tmp.FullName, "World of Warcraft", "_forever_");
        var sv = Path.Combine(game, "WTF", "Account", "ACCOUNTNAME", "SavedVariables");
        Directory.CreateDirectory(sv);
        Directory.CreateDirectory(Path.Combine(game, "Interface", "AddOns"));
        var real = SafeFs.SetGameDir(game)!;
        return (new GameDir(real, "_forever_"), Path.Combine(real, "WTF", "Account", "ACCOUNTNAME", "SavedVariables"));
    }

    private static void InstallLocal(GameDir dir, string version)
    {
        var target = Path.Combine(dir.AddOnsDir, Mp);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "ForeverMarketplace.toc"), "## Version: " + version + "\n");
        File.WriteAllText(Path.Combine(target, "Local.lua"), "-- egen kopia\n");
    }

    private Settings NewSettings()
    {
        var s = Settings.Load(Path.Combine(_tmp.FullName, "appdata"));
        s.UploadHotfix = false; s.UploadCreatureCache = false; s.UploadShots = false; s.ShareAuctionPrices = false;
        return s;
    }

    private sealed class Server : HttpMessageHandler
    {
        public Dictionary<string, byte[]> Files { get; } = new();
        public List<(string Path, byte[] Body)> Calls { get; } = new();
        public HttpStatusCode TradeStatus { get; set; } = HttpStatusCode.OK;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var body = req.Content is null ? [] : await req.Content.ReadAsByteArrayAsync(ct);
            var path = req.RequestUri!.AbsolutePath;
            lock (Calls) Calls.Add((path, body));
            if (path.StartsWith("/scout/", StringComparison.Ordinal) && Files.TryGetValue(path["/scout/".Length..], out var f))
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(f) };
            if (path == "/api/bidrag/handel")
            {
                var json = TradeStatus == HttpStatusCode.OK ? """{"accepted":2,"skipped":1}""" : """{"code":"bad-rows","detail":"nej"}""";
                return new HttpResponseMessage(TradeStatus) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
            }
            return new HttpResponseMessage(HttpStatusCode.NotFound);
        }
    }

    private static string Gunzip(byte[] gz)
    {
        using var s = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // ------------------------------------------------------------------ versionsinfon

    [Fact]
    public void MarketplaceFieldsAreReadOnlyWithSignatureAll()
    {
        var zip = Zip("0.6.0");
        var all = Verified(SignAll(Manifest(zip)));
        Assert.Equal("0.6.0", all.Marketplace);
        Assert.Equal(ReleaseKind.Marketplace, all.MarketplaceFile!.Kind);
        Assert.Equal("ForeverMarketplace-0.6.0.zip", all.MarketplaceFile.FileName);
        Assert.Same(all.MarketplaceFile, all.File(ReleaseKind.Marketplace));
        Assert.Equal("0.6.0", all.VersionOf(ReleaseKind.Marketplace));
        // Även Mac och Linux läser dem (signatureAll gäller alla plattformar).
        Assert.Equal("0.6.0", ReleaseVerifier.VerifyMac(SignAll(Manifest(zip)).ToJsonString(), _signer.Pem).Marketplace);

        // Utan signatureAll (bara signature2) är fälten osignerade – de finns inte för klienten.
        var old = Verified(Manifest(zip));
        Assert.False(old.SignedAll);
        Assert.Null(old.Marketplace);
        Assert.Null(old.MarketplaceFile);

        // Med signatureAll men utan fälten i den signerade listan: inte heller.
        var notListed = Verified(SignAll(Manifest(zip), "marketplace", "marketplaceFile", "marketplaceSha256", "marketplaceSig"));
        Assert.True(notListed.SignedAll);
        Assert.Null(notListed.MarketplaceFile);
    }

    [Fact]
    public void ABrokenMarketplaceEntryIsIgnoredButTheRestOfTheManifestStillCounts()
    {
        var n = Manifest(Zip("0.6.0"));
        n["marketplaceSha256"] = "inte-en-sha";
        var r = Verified(SignAll(n));
        Assert.Null(r.MarketplaceFile);
        Assert.Equal("1.0.7", r.Client);
        Assert.NotNull(r.AddonFile);
        // Ett ändrat fält efter signeringen gör däremot hela svaret ogiltigt.
        var signed = SignAll(Manifest(Zip("0.6.0")));
        signed["marketplace"] = "9.9.9";
        Assert.Equal(ErrorCodes.SignatureInvalid, Assert.IsType<ApiException>(Record.Exception(() => Verified(signed))).Code);
    }

    [Fact]
    public void TheZipIsCheckedLikeTheAddon()
    {
        var zip = Zip("0.6.0");
        var r = Verified(SignAll(Manifest(zip)));
        Assert.Equal("marketplace", ReleaseVerifier.KindName(ReleaseKind.Marketplace));
        Assert.Equal("ForeverScout-file/v1\nmarketplace\n0.6.0\n" + ApiClient.Sha256Hex(zip),
            Encoding.UTF8.GetString(ReleaseVerifier.FileMessage(ReleaseKind.Marketplace, "0.6.0", ApiClient.Sha256Hex(zip))));
        ReleaseVerifier.VerifyFile(zip, ReleaseKind.Marketplace, r.MarketplaceFile!, _signer.Pem);
        static string Code(Action a) => Assert.IsType<ApiException>(Record.Exception(a)).Code;
        Assert.Equal(ErrorCodes.ShaMismatch, Code(() => ReleaseVerifier.VerifyFile(Zip("0.6.1"), ReleaseKind.Marketplace, r.MarketplaceFile!, _signer.Pem)));
        Assert.Equal(ErrorCodes.SignatureInvalid, Code(() => ReleaseVerifier.VerifyFile(zip, ReleaseKind.Addon, r.MarketplaceFile!, _signer.Pem)));
        // En signatur för en annan filtyp (samma version och sha) godtas inte.
        var wrongKind = Verified(SignAll(Manifest(zip, kind: "addon")));
        Assert.Equal(ErrorCodes.SignatureInvalid, Code(() => ReleaseVerifier.VerifyFile(zip, ReleaseKind.Marketplace, wrongKind.MarketplaceFile!, _signer.Pem)));
        // En annan nyckel godtas inte.
        using var other = new TestSigner();
        Assert.Equal(ErrorCodes.SignatureInvalid, Code(() => ReleaseVerifier.VerifyFile(zip, ReleaseKind.Marketplace, r.MarketplaceFile!, other.Pem)));
    }

    // ------------------------------------------------------------------ installationsreglerna

    [Fact]
    public void DecideInstallsUpdatesAndNeverDowngrades()
    {
        var s = new Settings();
        var r = Verified(SignAll(Manifest(Zip("0.6.0"))));
        Assert.Equal(MarketplaceInstaller.Action.Install, MarketplaceInstaller.Decide(s, false, null, r));
        Assert.Equal(MarketplaceInstaller.Action.Update, MarketplaceInstaller.Decide(s, true, "0.5.6", r));
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, "0.6.0", r));
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, "0.7.0", r));      // nyare (CurseForge): rörs inte
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, "0.6.0-beta", r)); // samma version
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, null, r));         // mapp utan läsbar version
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, "v0.5", r));       // oläsbar version: rörs inte
        // Inget signerat paket: inget att göra.
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, false, null, Verified(Manifest(Zip("0.6.0")))));
        // Av-bockad eller avstängd av guiden: ingenting, inte ens en första installation.
        s.InstallMarketplace = false;
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, false, null, r));
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, true, "0.5.6", r));
        s.InstallMarketplace = true;
        s.FeaturesOff = [Features.Marketplace];
        Assert.False(s.MarketplaceOn);
        Assert.Equal(MarketplaceInstaller.Action.None, MarketplaceInstaller.Decide(s, false, null, r));
    }

    [Fact]
    public async Task InstallThenUpdateFromTheSignedZip()
    {
        var (dir, _) = Game();
        var s = NewSettings();
        var srv = new Server();
        using var api = new ApiClient("https://guide.wow4ever.se", srv);

        var z1 = Zip("0.5.6", extras: true);
        srv.Files["ForeverMarketplace-0.5.6.zip"] = z1;
        var r1 = Verified(SignAll(Manifest(z1, "0.5.6")));
        var res = await MarketplaceInstaller.UpdateAsync(api, dir, s, r1, _signer.Pem);
        Assert.NotNull(res);
        Assert.Null(res!.Error);
        Assert.Equal(MarketplaceInstaller.Action.Install, res.Done);
        Assert.Equal("0.5.6", MarketplaceInstaller.InstalledVersion(dir));
        Assert.Null(ReloadReminder.PendingMarketplace(s, DateTime.UtcNow)); // första installationen: ingen /reload-påminnelse
        // Bara filer under ForeverMarketplace/ i zip:en, bara tillåtna filtyper, inget utanför mappen.
        var target = AddonInstaller.TargetDir(dir, Mp);
        Assert.Equal(new[] { "Core/Init.lua", "ForeverMarketplace.toc", "ForeverMarketplace_Forever.toc" },
            Directory.GetFiles(target, "*", SearchOption.AllDirectories).Select(f => Path.GetRelativePath(target, f).Replace('\\', '/')).Order(StringComparer.Ordinal).ToArray());
        Assert.Equal(new[] { Mp }, Directory.GetDirectories(dir.AddOnsDir).Select(Path.GetFileName).ToArray()); // inget FMProbe, ingen ForeverScout
        Assert.False(File.Exists(Path.Combine(dir.AddOnsDir, "escape.lua")));

        // Nyare signerad version: uppdateras, och påminnelsen om /reload sätts.
        var z2 = Zip("0.6.0");
        srv.Files["ForeverMarketplace-0.6.0.zip"] = z2;
        res = await MarketplaceInstaller.UpdateAsync(api, dir, s, Verified(SignAll(Manifest(z2, "0.6.0"))), _signer.Pem);
        Assert.Equal(MarketplaceInstaller.Action.Update, res!.Done);
        Assert.Equal("0.5.6", res.Previous);
        Assert.Equal("0.6.0", MarketplaceInstaller.InstalledVersion(dir));
        Assert.Equal("0.6.0", ReloadReminder.PendingMarketplace(s, DateTime.UtcNow));
        Assert.False(Directory.Exists(target + ".old"));
        Assert.False(Directory.Exists(target + ".new"));

        // Samma version igen: inget hämtas.
        srv.Calls.Clear();
        Assert.Null(await MarketplaceInstaller.UpdateAsync(api, dir, s, Verified(SignAll(Manifest(z2, "0.6.0"))), _signer.Pem));
        Assert.Empty(srv.Calls);
    }

    [Fact]
    public async Task ANewerCopyIsNeverDowngradedAndUncheckingNeverDeletes()
    {
        var (dir, _) = Game();
        var s = NewSettings();
        var srv = new Server();
        using var api = new ApiClient("https://guide.wow4ever.se", srv);
        var zip = Zip("0.6.0");
        srv.Files["ForeverMarketplace-0.6.0.zip"] = zip;
        var r = Verified(SignAll(Manifest(zip)));

        InstallLocal(dir, "0.7.0"); // t.ex. från CurseForge
        Assert.Null(await MarketplaceInstaller.UpdateAsync(api, dir, s, r, _signer.Pem));
        Assert.Empty(srv.Calls);
        Assert.Equal("0.7.0", MarketplaceInstaller.InstalledVersion(dir));

        // Äldre kopia men inställningen av: inget installeras, och addonen ligger kvar.
        Directory.Delete(AddonInstaller.TargetDir(dir, Mp), true);
        InstallLocal(dir, "0.5.0");
        s.InstallMarketplace = false;
        Assert.Null(await MarketplaceInstaller.UpdateAsync(api, dir, s, r, _signer.Pem));
        Assert.Empty(srv.Calls);
        Assert.Equal("0.5.0", MarketplaceInstaller.InstalledVersion(dir));
        Assert.True(File.Exists(Path.Combine(AddonInstaller.TargetDir(dir, Mp), "Local.lua")));

        // Avstängd av guiden: samma sak.
        s.InstallMarketplace = true;
        s.FeaturesOff = [Features.Marketplace];
        Assert.Null(await MarketplaceInstaller.UpdateAsync(api, dir, s, r, _signer.Pem));
        Assert.Empty(srv.Calls);
    }

    [Fact]
    public async Task ABadSignatureOrAMismatchedPackageInstallsNothing()
    {
        var (dir, _) = Game();
        var s = NewSettings();
        var srv = new Server();
        using var api = new ApiClient("https://guide.wow4ever.se", srv);
        InstallLocal(dir, "0.5.6");

        var zip = Zip("0.6.0");
        srv.Files["ForeverMarketplace-0.6.0.zip"] = zip;
        var res = await MarketplaceInstaller.UpdateAsync(api, dir, s, Verified(SignAll(Manifest(zip, kind: "addon"))), _signer.Pem);
        Assert.Equal(ErrorCodes.SignatureInvalid, Assert.IsAssignableFrom<ScoutException>(res!.Error).Code);
        Assert.Equal("0.5.6", MarketplaceInstaller.InstalledVersion(dir));

        // Fel innehåll i filen (sha stämmer inte med den signerade).
        srv.Files["ForeverMarketplace-0.6.0.zip"] = Zip("0.6.0", extras: true);
        res = await MarketplaceInstaller.UpdateAsync(api, dir, s, Verified(SignAll(Manifest(zip))), _signer.Pem);
        Assert.Equal(ErrorCodes.ShaMismatch, Assert.IsAssignableFrom<ScoutException>(res!.Error).Code);

        // Paketets .toc säger en annan version än den signerade: installeras inte (annars samma byte vid varje kontroll).
        var odd = Zip("0.6.0", foreverToc: "0.0.1");
        srv.Files["ForeverMarketplace-0.6.0.zip"] = odd;
        res = await MarketplaceInstaller.UpdateAsync(api, dir, s, Verified(SignAll(Manifest(odd))), _signer.Pem);
        Assert.Equal(ErrorCodes.AddonInvalid, Assert.IsAssignableFrom<ScoutException>(res!.Error).Code);
        Assert.Equal("0.5.6", MarketplaceInstaller.InstalledVersion(dir));
        Assert.True(File.Exists(Path.Combine(AddonInstaller.TargetDir(dir, Mp), "Local.lua")));
    }

    [Fact]
    public void AFailedSwapPutsTheOldMarketplaceBackAndLeavesForeverScoutAlone()
    {
        var (dir, _) = Game();
        SafeFs.UseAppDataDir(Path.Combine(_tmp.FullName, "appdata"));
        AddonInstaller.Install(dir, AddonInstaller.FromZip(Zip("0.5.6"), Mp), Mp);
        Assert.Equal("0.5.6", MarketplaceInstaller.InstalledVersion(dir));
        Assert.Null(AddonInstaller.InstalledVersion(dir)); // ForeverScout rörs inte

        var broken = AddonInstaller.FromZip(Zip("0.6.0", foreverToc: "0.0.1"), Mp);
        var ex = Assert.IsAssignableFrom<ScoutException>(Record.Exception(() => AddonInstaller.Install(dir, broken, Mp)));
        Assert.Equal(ErrorCodes.AddonInvalid, ex.Code);
        Assert.Equal("0.5.6", MarketplaceInstaller.InstalledVersion(dir));
        Assert.False(Directory.Exists(AddonInstaller.TargetDir(dir, Mp) + ".old"));

        AddonInstaller.Install(dir, AddonInstaller.FromZip(Zip("0.6.0"), Mp), Mp);
        Assert.Equal("0.6.0", MarketplaceInstaller.InstalledVersion(dir));
        Assert.False(Directory.Exists(AddonInstaller.TargetDir(dir, Mp) + ".new"));
        Assert.False(Directory.Exists(AddonInstaller.TargetDir(dir)));
        Assert.Throws<ArgumentException>(() => AddonInstaller.TargetDir(dir, "SomeOtherAddon"));
    }

    [Fact]
    public void SafeFsAllowsOnlyTheMarketplaceFolderAndItsFileWhenSharing()
    {
        var (dir, sv) = Game();
        File.WriteAllText(Path.Combine(sv, TradePrices.FileName), "ForeverMarketplaceDB = {}\n");
        File.WriteAllText(Path.Combine(sv, "Other.lua"), "Other = {}\n");
        var file = Path.Combine(sv, TradePrices.FileName);

        SafeFs.TradeFilesAllowed = false;
        Assert.Throws<SafeFsException>(() => SafeFs.ReadAllBytes(file));
        Assert.Empty(WowLocator.TradeFiles(dir));
        SafeFs.TradeFilesAllowed = true;
        Assert.NotEmpty(SafeFs.ReadAllBytes(file));
        Assert.Equal(file, Assert.Single(WowLocator.TradeFiles(dir)), ignoreCase: true);
        Assert.Throws<SafeFsException>(() => SafeFs.ReadAllBytes(Path.Combine(sv, "Other.lua")));
        Assert.Throws<SafeFsException>(() => SafeFs.WriteAllText(file, "x")); // bara läsa

        SafeFs.CreateDirectory(AddonInstaller.TargetDir(dir, Mp));
        SafeFs.WriteAllText(Path.Combine(AddonInstaller.TargetDir(dir, Mp), "x.lua"), "x");
        Assert.Throws<SafeFsException>(() => SafeFs.CreateDirectory(Path.Combine(dir.AddOnsDir, "SomeOtherAddon")));
        Assert.Throws<SafeFsException>(() => SafeFs.CreateDirectory(Path.Combine(dir.AddOnsDir, "ForeverMarketplace2")));
    }

    // ------------------------------------------------------------------ priser från handelschatten

    /// <summary>
    /// Forever Marketplaces fil som spelet skriver den – med säljarnamn, GUID:er, meddelanden och viskningar i de andra
    /// fälten (och ett namn inne i en prisrad) som aldrig får lämna datorn.
    /// </summary>
    private static string MarketFile(long t1, long t2, long t3, string extraRow = "") => $$"""

ForeverMarketplaceDB = {
	["config"] = {
		["share"] = false,
		["channels"] = { ["trade"] = true, },
	},
	["listings"] = {
		["L1"] = {
			["seller"] = "Sellername-Realm",
			["message"] = "WTS [Linen Cloth] 5s PST Sellername",
			["guid"] = "Player-4701-0ABCDEF1",
			["note"] = [[long
text from Whispername]],
			["esc"] = "Quoted \"Escapename\" \\ \65\66",
		},
	},
	["players"] = {
		["Player-4701-0ABCDEF1"] = { ["name"] = "Sellername", ["class"] = "MAGE", },
	},
	["prices"] = {
		[2589] = {
			{ ["t"] = {{t1}}, ["p"] = 500, ["k"] = "S", ["who"] = "Pricewho", },
			{ ["t"] = {{t2}}, ["p"] = 450, ["k"] = "B", ["f"] = "A", ["r"] = "Hardcore", },
			{ ["t"] = {{t2}}, ["p"] = 1, ["k"] = "X", },
			{ ["t"] = {{t2}}, ["p"] = -5, ["k"] = "S", },
		},
		[2592] = {
			{ ["t"] = {{t3}}, ["p"] = 1200, ["k"] = "S", ["f"] = "horde", ["r"] = "Name\nWith newline", },{{extraRow}}
		},
		["Sellername"] = {
			{ ["t"] = {{t3}}, ["p"] = 7, ["k"] = "S", },
		},
	},
	["trades"] = {
		{ ["with"] = "Buyername", ["msg"] = "whisper secret", },
	},
	["seq"] = 3,
	["schema_version"] = 4,
}
OtherGlobal = {
	["x"] = "Leakedname",
}

""";

    private static readonly string[] Secrets =
        ["Sellername", "Whispername", "Escapename", "Buyername", "Pricewho", "Leakedname", "Player-4701", "WTS", "Linen", "whisper", "Realm", "newline"];

    [Fact]
    public void ParseFieldKeepsOnlyThePricesAndStillChecksTheWholeFile()
    {
        var text = MarketFile(Now - 7200, Now - 3600, Now - 60);
        var prices = Assert.IsType<LuaTable>(LuaParser.ParseField(Encoding.UTF8.GetBytes(text), TradePrices.Global, TradePrices.Field));
        Assert.Equal(3, prices.Count);
        Assert.Equal(4, prices.Table(2589L)!.Array().Count());
        // Samma tabell som den vanliga parsern ger – kasseringsläget ändrar inte hur filen läses.
        var full = (LuaTable)LuaParser.ParseGlobals(Encoding.UTF8.GetBytes(text))[TradePrices.Global]!;
        Assert.Equal(full.Table("prices")!.Keys, prices.Keys);
        // Saknad global/fält och en global som inte är en tabell: null.
        Assert.Null(LuaParser.ParseField(Encoding.UTF8.GetBytes(text), "NoSuchDB", "prices"));
        Assert.Null(LuaParser.ParseField(Encoding.UTF8.GetBytes(text), TradePrices.Global, "nothing"));
        Assert.Null(LuaParser.ParseField(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = \"x\"\n"), TradePrices.Global, "prices"));
        // En halvskriven fil (spelet skriver fortfarande) är ett fel, även om den trasiga delen ligger utanför prices.
        Assert.Throws<LuaParseException>(() => LuaParser.ParseField(Encoding.UTF8.GetBytes(text[..(text.Length - 30)]), TradePrices.Global, "prices"));
        Assert.Throws<LuaParseException>(() => LuaParser.ParseField(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = { [\"listings\"] = { \"open"), TradePrices.Global, "prices"));
        Assert.False(TradePrices.Read(Encoding.UTF8.GetBytes(text[..(text.Length - 30)])).Complete);
    }

    [Fact]
    public void OnlyItemSidePriceTimeFactionAndRulesetAreSent()
    {
        long t1 = Now - 7200, t2 = Now - 3600, t3 = Now - 60;
        var read = TradePrices.Read(Encoding.UTF8.GetBytes(MarketFile(t1, t2, t3)));
        Assert.True(read.Complete);
        var rows = TradePrices.Select(read.Rows, null, Now);
        Assert.Equal(
            new[] { new TradePriceRow(2589, "S", 500, t1, null, null), new TradePriceRow(2589, "B", 450, t2, "alliance", "Hardcore"), new TradePriceRow(2592, "S", 1200, t3, "horde", null) },
            rows);
        var json = Encoding.UTF8.GetString(TradePrices.Payload("0.5.6", rows));
        Assert.Equal($$"""{"v":1,"source":"forever-marketplace","addon":"0.5.6","rows":[[2589,"S",500,{{t1}},null,null],[2589,"B",450,{{t2}},"alliance","Hardcore"],[2592,"S",1200,{{t3}},"horde",null]]}""", json);
        foreach (var bad in Secrets) Assert.DoesNotContain(bad, json, StringComparison.OrdinalIgnoreCase);
        // En konstig addonversion skickas inte.
        Assert.Contains("\"addon\":null", Encoding.UTF8.GetString(TradePrices.Payload("<script>", rows)));
        // Fraktion: båda formerna godtas.
        Assert.Equal(new string?[] { "alliance", "horde", "alliance", "horde", null, null }, new object?[] { "A", "H", "Alliance", "horde", "neutral", 1L }.Select(TradePrices.Faction).ToArray());
    }

    [Fact]
    public void SelectUsesTheWatermarkAndAgeLimits()
    {
        var rows = new List<TradePriceRow>
        {
            new(1, "S", 10, Now - 40L * 86400, null, null), // för gammal
            new(1, "S", 11, Now - 100, null, null),
            new(1, "S", 11, Now - 100, null, null),          // dubblett
            new(2, "B", 12, Now - 50, null, null),
            new(3, "S", 13, Now + 3 * 86400L, null, null),   // framtid
        };
        Assert.Equal(2, TradePrices.Select(rows, null, Now).Count);
        Assert.Equal(new[] { new TradePriceRow(2, "B", 12, Now - 50, null, null) }, TradePrices.Select(rows, Now - 100, Now)); // bara NYARE än vattenmärket
        Assert.Empty(TradePrices.Select(rows, Now - 50, Now));
    }

    [Fact]
    public async Task SyncSendsOnlyNewRowsAndNeverTheFile()
    {
        var (dir, sv) = Game();
        InstallLocal(dir, "0.5.6");
        long t1 = Now - 7200, t2 = Now - 3600, t3 = Now - 60;
        var file = Path.Combine(sv, TradePrices.FileName);
        File.WriteAllText(file, MarketFile(t1, t2, t3));
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = s.TradeOn;
        var srv = new Server();
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(2, report.TradeRows); // serverns "accepted"
        var call = Assert.Single(srv.Calls, c => c.Path == "/api/bidrag/handel");
        var body = Gunzip(call.Body);
        using (var doc = JsonDocument.Parse(body))
        {
            Assert.Equal(new[] { "addon", "rows", "source", "v" }, doc.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
            Assert.Equal("0.5.6", doc.RootElement.GetProperty("addon").GetString());
            Assert.Equal(3, doc.RootElement.GetProperty("rows").GetArrayLength());
        }
        foreach (var bad in Secrets) Assert.DoesNotContain(bad, body, StringComparison.OrdinalIgnoreCase);
        var key = Privacy.FileKey(file);
        Assert.Equal(t3, s.TradeMark[key]);
        // Loggen säger bara antal – inga namn, inga meddelanden, ingen sökväg.
        var log = File.ReadAllText(UploadLog.PathFor);
        Assert.Contains("handel", log);
        foreach (var bad in Secrets.Append("ACCOUNTNAME")) Assert.DoesNotContain(bad, log, StringComparison.OrdinalIgnoreCase);

        // Oförändrad fil: inget skickas.
        srv.Calls.Clear();
        await up.SyncAsync(dir, force: false);
        Assert.DoesNotContain(srv.Calls, c => c.Path == "/api/bidrag/handel");

        // Spelet sparar igen med ett nytt pris: bara det skickas.
        File.WriteAllText(file, MarketFile(t1, t2, t3, "\n\t\t\t{ [\"t\"] = " + (Now - 30) + ", [\"p\"] = 1100, [\"k\"] = \"B\", },"));
        srv.Calls.Clear();
        await up.SyncAsync(dir, force: false);
        using var d2 = JsonDocument.Parse(Gunzip(Assert.Single(srv.Calls, c => c.Path == "/api/bidrag/handel").Body));
        var only = Assert.Single(d2.RootElement.GetProperty("rows").EnumerateArray());
        Assert.Equal("[2592,\"B\",1100," + (Now - 30) + ",null,null]", only.GetRawText());
        Assert.Equal(Now - 30, s.TradeMark[key]);
    }

    [Fact]
    public async Task ARejectedOrRateLimitedUploadMarksNothing()
    {
        var (dir, sv) = Game();
        var file = Path.Combine(sv, TradePrices.FileName);
        File.WriteAllText(file, MarketFile(Now - 7200, Now - 3600, Now - 60));
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        var srv = new Server { TradeStatus = HttpStatusCode.BadRequest };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        var report = await up.SyncAsync(dir, force: false);
        Assert.Equal("bad-rows", Assert.IsType<ApiException>(report.Error).Code);
        Assert.False(report.WillRetry);
        Assert.Empty(s.TradeMark);
        Assert.Empty(s.TradeSha);

        srv.TradeStatus = HttpStatusCode.TooManyRequests; // 429: hela körningen väntar (backoff), inget markeras
        report = await up.SyncAsync(dir, force: false);
        Assert.True(report.WillRetry);
        Assert.NotNull(s.NextRetryUtc);
        Assert.Empty(s.TradeMark);

        srv.TradeStatus = HttpStatusCode.OK;
        report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(Now - 60, s.TradeMark[Privacy.FileKey(file)]);
        Assert.Null(s.NextRetryUtc);
    }

    [Fact]
    public async Task NothingIsReadOrSentWhenSharingIsOffOrTheGuideSwitchedItOff()
    {
        var (dir, sv) = Game();
        File.WriteAllText(Path.Combine(sv, TradePrices.FileName), MarketFile(Now - 7200, Now - 3600, Now - 60));
        var srv = new Server();
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };

        var s = NewSettings();
        s.ShareTradePrices = false;
        SafeFs.TradeFilesAllowed = s.TradeOn;
        Assert.Null((await new Uploader(api, s).SyncAsync(dir, force: false)).Error);
        Assert.DoesNotContain(srv.Calls, c => c.Path == "/api/bidrag/handel");
        var preview = UploadPreview.Build(api, dir, s);
        Assert.Contains(TradePrices.FileName, preview);
        Assert.DoesNotContain("/api/bidrag/handel", preview);

        s.ShareTradePrices = true;
        s.FeaturesOff = [Features.Trade];
        Assert.False(s.TradeOn);
        SafeFs.TradeFilesAllowed = true; // även om SafeFs skulle tillåta filen: funktionen är avstängd
        Assert.Null((await new Uploader(api, s).SyncAsync(dir, force: false)).Error);
        Assert.DoesNotContain(srv.Calls, c => c.Path == "/api/bidrag/handel");
    }

    [Fact]
    public void ThePreviewShowsTheRowsButNeverNamesOrMessages()
    {
        var (dir, sv) = Game();
        InstallLocal(dir, "0.5.6");
        File.WriteAllText(Path.Combine(sv, TradePrices.FileName), MarketFile(Now - 7200, Now - 3600, Now - 60));
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        using var api = new ApiClient("https://guide.wow4ever.se", new Server());
        foreach (var lang in new[] { "sv", "en" })
        {
            Strings.Apply(lang);
            var text = UploadPreview.Build(api, dir, s);
            Assert.Contains("/api/bidrag/handel", text);
            Assert.Contains("[2589,\"S\",500,", text);
            Assert.Contains("\"addon\":\"0.5.6\"", text);
            foreach (var bad in Secrets) Assert.DoesNotContain(bad, text, StringComparison.OrdinalIgnoreCase);
        }
        Strings.Apply("sv");
    }

    // ------------------------------------------------------------------ inställningar, flaggor, påminnelsen, introt

    [Fact]
    public void BothAreOnByDefaultAlsoForOldSettingsFiles()
    {
        var s = new Settings();
        Assert.True(s.InstallMarketplace);
        Assert.True(s.ShareTradePrices);
        Assert.False(s.MarketplaceIntroShown);
        Assert.True(s.MarketplaceOn);
        Assert.True(s.TradeOn);

        var appdata = Path.Combine(_tmp.FullName, "old");
        Directory.CreateDirectory(appdata);
        File.WriteAllText(Path.Combine(appdata, "settings.json"), """{ "Language": "sv", "ShareAuctionPrices": true, "AuctionSha": null }""");
        var old = Settings.Load(appdata);
        Assert.True(old.InstallMarketplace);
        Assert.True(old.ShareTradePrices);
        Assert.NotNull(old.TradeSha);
        Assert.NotNull(old.TradeMark);

        // Av-bockat sparas och gäller efter omstart.
        old.InstallMarketplace = false;
        old.ShareTradePrices = false;
        old.TradeMark["k"] = 42;
        old.Save();
        var again = Settings.Load(appdata);
        Assert.False(again.InstallMarketplace);
        Assert.False(again.ShareTradePrices);
        Assert.Equal(42, again.TradeMark["K"]); // nyckeln jämförs skiftlägesokänsligt, som de andra
    }

    [Fact]
    public void TheGuideCanSwitchBothOffWithoutAClientRelease()
    {
        Assert.Equal(new[] { "marketplace", "trade" }, Features.Parse("marketplace,trade,unknown").ToArray());
        Assert.Contains(Features.Marketplace, Features.Known);
        Assert.Contains(Features.Trade, Features.Known);
        var s = new Settings { FeaturesOff = [Features.Marketplace, Features.Trade] };
        Assert.False(s.MarketplaceOn);
        Assert.False(s.TradeOn);
        // Inställningarna ändras inte – slås funktionen på igen gäller de som förut.
        Assert.True(s.InstallMarketplace);
        Assert.True(s.ShareTradePrices);
    }

    [Fact]
    public void TheReloadReminderCoversMarketplaceUpdates()
    {
        var s = new Settings();
        var t = new DateTime(2026, 11, 29, 12, 0, 0, DateTimeKind.Utc);
        Assert.False(ReloadReminder.OnMarketplaceInstalled(s, null, "0.6.0", t)); // första installationen
        Assert.True(ReloadReminder.OnMarketplaceInstalled(s, "0.5.6", "0.6.0", t));
        Strings.Apply("sv");
        Assert.Equal(Strings.F("reload.notice.marketplace", "0.6.0"), GameWatch.Current(s, false, t.AddMinutes(1))!.Title);
        // ForeverScouts påminnelse går före.
        Assert.True(ReloadReminder.OnInstalled(s, "1.0.51", "1.0.52", t));
        Assert.Equal(Strings.F("reload.notice", "1.0.52"), GameWatch.Current(s, false, t.AddMinutes(1))!.Title);
        // Spelet sparar efter bytet: båda tas bort.
        Assert.True(ReloadReminder.OnGameSaved(s, t.AddMinutes(2)));
        Assert.Null(ReloadReminder.PendingMarketplace(s, t.AddMinutes(3)));
        Assert.Null(GameWatch.Current(s, false, t.AddMinutes(3)));
        // Efter ett dygn försvinner den ändå.
        ReloadReminder.OnMarketplaceInstalled(s, "0.6.0", "0.7.0", t);
        Assert.True(ReloadReminder.Expire(s, t + ReloadReminder.MaxAge + TimeSpan.FromMinutes(1)));
        Assert.Null(s.MarketplaceReloadVersion);
    }

    [Fact]
    public void TheIntroIsShownOnce()
    {
        var s = new Settings();
        Assert.True(MarketplaceIntro.Take(s));
        Assert.False(MarketplaceIntro.Take(s));
        foreach (var lang in new[] { "sv", "en" })
        {
            Strings.Apply(lang);
            Assert.Contains("Forever Marketplace", Strings.S("intro.marketplace"));
            Assert.Contains("Forever Marketplace", Strings.S("set.marketplace"));
        }
        Strings.Apply("sv");
        Assert.Contains("Inställningar", Strings.S("intro.marketplace"));
    }
}
