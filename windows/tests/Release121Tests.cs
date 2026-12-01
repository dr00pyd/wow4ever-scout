using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using ForeverScout.Core;

namespace ForeverScout.Tests;

/// <summary>
/// 1.0.21: annonsloggen <c>ForeverMarketplaceDB.activity</c> – vad som köps, säljs, byts och erbjuds i handelschatten,
/// utan namn. Bara de tolv nycklarna lämnar parsern (aldrig namn, GUID:er, meddelanden eller fritext – varken i kroppen,
/// i "Visa vad som skickas" eller i uploads.log), raden skickas som exakt tolv positioner, varje valideringsregel,
/// vattenmärkena för priser och annonser var för sig, en äldre server utan de nya svarsfälten, funktionsflaggan, och en
/// fil utan <c>activity</c> som beter sig precis som i 1.0.20. Plattformsoberoende.
/// </summary>
public sealed class Release121Tests : IDisposable
{
    private readonly DirectoryInfo _tmp = TestEnv.Temp("fs-121-");
    private static readonly long Now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    private static readonly long P1 = Now - 7200, P2 = Now - 3600;
    private static readonly long A1 = Now - 5000, A2 = Now - 4000, A3 = Now - 3000, A4 = Now - 2000, A5 = Now - 1000;

    public void Dispose()
    {
        SafeFs.SetGameDir(null);
        SafeFs.TradeFilesAllowed = false;
        SafeFs.UseAppDataDir(TestEnv.AppData);
        Strings.Apply("sv");
        try { _tmp.Delete(true); } catch (IOException) { }
    }

    // ------------------------------------------------------------------ hjälp

    private (GameDir Dir, string File) Game(string version = "0.5.8")
    {
        var game = Path.Combine(_tmp.FullName, "World of Warcraft", "_forever_");
        Directory.CreateDirectory(Path.Combine(game, "WTF", "Account", "ACCOUNTNAME", "SavedVariables"));
        Directory.CreateDirectory(Path.Combine(game, "Interface", "AddOns"));
        var real = SafeFs.SetGameDir(game)!;
        var dir = new GameDir(real, "_forever_");
        var target = Path.Combine(dir.AddOnsDir, AddonInstaller.MarketplaceName);
        Directory.CreateDirectory(target);
        File.WriteAllText(Path.Combine(target, "ForeverMarketplace.toc"), "## Version: " + version + "\n");
        return (dir, Path.Combine(real, "WTF", "Account", "ACCOUNTNAME", "SavedVariables", TradePrices.FileName));
    }

    private Settings NewSettings()
    {
        var s = Settings.Load(Path.Combine(_tmp.FullName, "appdata"));
        s.UploadHotfix = false; s.UploadCreatureCache = false; s.UploadShots = false; s.ShareAuctionPrices = false;
        return s;
    }

    private sealed class Server : HttpMessageHandler
    {
        public List<string> Bodies { get; } = new();
        public HttpStatusCode Status { get; set; } = HttpStatusCode.OK;
        /// <summary>Svaret vid 200. Standard: en server som känner <c>activity</c>.</summary>
        public string Ok { get; set; } = """{"accepted":2,"skipped":1,"activityAccepted":4,"activitySkipped":1}""";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            var body = req.Content is null ? [] : await req.Content.ReadAsByteArrayAsync(ct);
            if (req.RequestUri!.AbsolutePath != "/api/bidrag/handel") return new HttpResponseMessage(HttpStatusCode.NotFound);
            lock (Bodies) Bodies.Add(Gunzip(body));
            var json = Status == HttpStatusCode.OK ? Ok : """{"code":"bad-rows","detail":"nej"}""";
            return new HttpResponseMessage(Status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        }
    }

    private static string Gunzip(byte[] gz)
    {
        using var s = new GZipStream(new MemoryStream(gz), CompressionMode.Decompress);
        using var ms = new MemoryStream();
        s.CopyTo(ms);
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>
    /// En sparfil som Forever Marketplace skriver den, med annonsloggen – och med sådant som ALDRIG får lämna datorn
    /// instoppat överallt: i de andra fälten, och inne i raderna i <c>activity</c> (säljarnamn, GUID, meddelande,
    /// fritextbeskrivning av tjänsten, föremålsnamn, plats, nästlade tabeller, lösa strängar och fritext i de tillåtna
    /// nycklarna). Filen kan vara handredigerad eller skriven av en äldre/annan version av addonen.
    /// </summary>
    private static string MarketFile(string extraPrice = "", string extraActivity = "", bool activity = true) => $$"""

ForeverMarketplaceDB = {
	["listings"] = {
		["L1"] = {
			["seller"] = "Actseller-Realmx",
			["original_message"] = "WTS [Sageblade] 40g Actwhisper",
			["guid"] = "Player-4701-0ACT0001",
			["service"] = "Freetextservice all enchants your mats",
		},
	},
	["prices"] = {
		[2589] = {
			{ ["t"] = {{P1}}, ["p"] = 500, ["k"] = "S", },
			{ ["t"] = {{P2}}, ["p"] = 450, ["k"] = "B", ["f"] = "A", },{{extraPrice}}
		},
	},{{(activity ? ActivityField(extraActivity) : "")}}
	["players"] = {
		["Player-4701-0ACT0001"] = { ["name"] = "Actplayer", },
	},
	["schema_version"] = 5,
}

""";

    private static string ActivityField(string extra) => $$"""

	["activity"] = {
		{
			["t"] = {{A1}}, ["y"] = "S", ["i"] = 12843, ["q"] = 20, ["p"] = 150000, ["u"] = "u", ["f"] = "alliance", ["r"] = "pve",
			["seller"] = "Rowseller-Realmx",
			["guid"] = "Player-4701-0ACT0002",
			["original_message"] = "WTS 20x Rowmessage cheap pst",
			["service"] = "Rowfreetext",
			["item_name"] = "Rowitemname",
			["want_name"] = "Rowwantname",
			["location"] = "Rowlocation",
			["channel"] = "Rowchannel",
			["nested"] = { ["name"] = "Rownested", "Rowpositional", { ["deep"] = "Rowdeep", }, },
			"Rowloose",
			[7] = "Rownumbered",
			["note"] = [[Rowlong
text]],
		}, -- [1]
		{ ["t"] = {{A2}}, ["y"] = "R", ["pr"] = "Blacksmithing", ["i"] = 22383, ["m"] = "c", ["f"] = "H", ["u"] = "Rowunit", ["sp"] = "Rowspell", }, -- [2]
		{ ["t"] = {{A3}}, ["y"] = "O", ["pr"] = "Enchanting", ["sp"] = 20034, ["p"] = 0, ["m"] = "k", ["f"] = "Rowfaction", ["pr_text"] = "Rowprtext", }, -- [3]
		{ ["t"] = {{A4}}, ["y"] = "T", ["i"] = 8846, ["w"] = 8831, ["q"] = 5, ["pr"] = "Rowfreecraft enchanting with all mats", ["m"] = "Rowmats", }, -- [4]
		{ ["t"] = {{A5}}, ["y"] = "B", ["i"] = 2589, ["p"] = 450, ["u"] = "s", ["r"] = "Hardcore", ["w"] = { ["name"] = "Rowwanttable", }, }, -- [5]
		{ ["t"] = {{A5}}, ["y"] = "O", ["pr"] = "Rowonlyfreetext", }, -- tjänst utan nyckel ur listan och utan föremål: ingen rad
		{ ["t"] = {{A5}}, ["y"] = "S", ["item_name"] = "Rownoid", }, -- vara utan föremåls-id: ingen rad
		{ ["t"] = "Rowtime", ["y"] = "S", ["i"] = 1, },
		{ ["t"] = {{A5}}, ["y"] = "Rowkind", ["i"] = 1, },
		"Rowstring",
		["Rowkey"] = { ["t"] = {{A5}}, ["y"] = "S", ["seller"] = "Rowkeyseller", },{{extra}}
	},
""";

    /// <summary>Allt i filen ovan som inte får synas någonstans utanför den.</summary>
    private static readonly string[] Secrets =
    [
        "Actseller", "Actwhisper", "Actplayer", "Freetextservice", "Sageblade", "Realmx", "Player-4701", "0ACT000",
        "Rowseller", "Rowmessage", "Rowfreetext", "Rowitemname", "Rowwantname", "Rowlocation", "Rowchannel", "Rownested",
        "Rowpositional", "Rowdeep", "Rowloose", "Rownumbered", "Rowlong", "Rowunit", "Rowspell", "Rowfaction", "Rowprtext",
        "Rowfreecraft", "Rowmats", "Rowwanttable", "Rowonlyfreetext", "Rownoid", "Rowtime", "Rowkind", "Rowstring", "Rowkey",
        "original_message", "item_name", "want_name", "ACCOUNTNAME",
    ];

    private static void AssertNoSecrets(string text)
    {
        foreach (var bad in Secrets) Assert.DoesNotContain(bad, text, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>De fem raderna i filen ovan som de ska skickas – exakt tolv positioner: t,y,i,q,p,u,pr,sp,w,m,f,r.</summary>
    private static string[] ExpectedActivity =>
    [
        $"""[{A1},"S",12843,20,150000,"u",null,null,null,null,"alliance","pve"]""",
        $"""[{A2},"R",22383,null,null,null,"Blacksmithing",null,null,"c","horde",null]""",
        $"""[{A3},"O",null,null,0,null,"Enchanting",20034,null,"k",null,null]""",
        $"""[{A4},"T",8846,5,null,null,null,null,8831,null,null,null]""",
        $"""[{A5},"B",2589,null,450,"s",null,null,null,null,null,"Hardcore"]""",
    ];

    /// <summary>Raderna som <see cref="TradePrices.Read"/> ger för en fil med bara de här raderna i <c>activity</c>.</summary>
    private static List<TradeActivityRow> Acts(params string[] rows)
    {
        var read = TradePrices.Read(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = {\n[\"activity\"] = {\n" + string.Join("\n", rows.Select(r => r + ",")) + "\n},\n}\n"));
        Assert.True(read.Complete);
        Assert.Null(read.ActivityProblem);
        return read.Activity;
    }

    private static TradeActivityRow One(string row) => Assert.Single(Acts(row));

    // ------------------------------------------------------------------ parsern: bara de tolv nycklarna

    private static void Walk(object? v, List<string> strings)
    {
        if (v is string s) strings.Add(s);
        else if (v is LuaTable t)
            foreach (var p in t.Pairs) { Walk(p.Key, strings); Walk(p.Value, strings); }
    }

    [Fact]
    public void OnlyTheTwelveKeysOfARowEverLeaveTheParser()
    {
        var bytes = Encoding.UTF8.GetBytes(MarketFile());
        var fields = new Dictionary<string, IReadOnlySet<string>?> { [TradePrices.Field] = null, [TradeActivity.Field] = TradeActivity.Keys };
        var got = LuaParser.ParseFields(bytes, TradePrices.Global, fields);
        Assert.Equal(new[] { "activity", "prices" }, got.Keys.Order().ToArray()); // inget annat av ForeverMarketplaceDB
        var list = Assert.IsType<LuaTable>(got["activity"]);
        var rows = list.Array().ToList();
        Assert.Equal(list.Count, rows.Count);
        Assert.Equal(10, rows.Count); // tio tabeller i listan (strängen "Rowstring" kasseras)
        foreach (var o in rows)
        {
            var row = Assert.IsType<LuaTable>(o);
            foreach (var p in row.Pairs)
            {
                Assert.Contains(Assert.IsType<string>(p.Key), TradeActivity.Keys);
                Assert.IsNotType<LuaTable>(p.Value); // aldrig en nästlad tabell
            }
        }
        // Namn, GUID:er, meddelanden och övrig fritext i raderna finns inte i minnet – bara fritext som stod i en av de
        // tolv nycklarna (den tas bort av valideringen, se nedan).
        var strings = new List<string>();
        Walk(list, strings);
        foreach (var gone in new[] { "Rowseller", "Rowmessage", "Rowfreetext", "Rowitemname", "Rowwantname", "Rowlocation", "Rowchannel", "Rownested",
                     "Rowpositional", "Rowdeep", "Rowloose", "Rownumbered", "Rowlong", "Rowprtext", "Rowwanttable", "Rownoid", "Rowstring", "Rowkey", "Player-4701" })
            Assert.DoesNotContain(strings, s => s.Contains(gone, StringComparison.OrdinalIgnoreCase));

        // Samma prislista som förut, och ParseField (1.0.20) ger samma värde som ParseFields.
        var prices = Assert.IsType<LuaTable>(LuaParser.ParseField(bytes, TradePrices.Global, TradePrices.Field));
        Assert.Equal(2, prices.Table(2589L)!.Array().Count());
        Assert.Equal(2, ((LuaTable)got["prices"]!).Table(2589L)!.Array().Count());

        // Hela filen kontrolleras fortfarande: en halvskriven fil är ett fel, var den än är trasig.
        var text = MarketFile();
        Assert.Throws<LuaParseException>(() => LuaParser.ParseFields(Encoding.UTF8.GetBytes(text[..(text.Length - 30)]), TradePrices.Global, fields));
        Assert.Throws<LuaParseException>(() => LuaParser.ParseFields(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = { [\"activity\"] = { { [\"t\"] = 1, [\"seller\"] = \"open"), TradePrices.Global, fields));
        Assert.Throws<LuaParseException>(() => LuaParser.ParseFields(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = { [\"activity\"] = { { [\"t\"] = f(), }, }, }"), TradePrices.Global, fields));
        Assert.False(TradePrices.Read(Encoding.UTF8.GetBytes(text[..(text.Length - 30)])).Complete);
    }

    [Fact]
    public void ActivityThatIsNotAListGivesNoRowsAndThePricesAreStillRead()
    {
        foreach (var value in new[] { "\"Rowstring\"", "17", "true" })
        {
            var read = TradePrices.Read(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = { [\"activity\"] = " + value + ", [\"prices\"] = { [2589] = { { t = " + P1 + ", p = 5, k = \"S\" }, }, }, }"));
            Assert.True(read.Complete);
            Assert.Empty(read.Activity);
            Assert.Equal("bad-activity", read.ActivityProblem);
            Assert.Single(read.Rows);
        }
        // nil och saknat fält: inget fel – en addon före annonsloggen.
        foreach (var file in new[] { "ForeverMarketplaceDB = { [\"activity\"] = nil, }", "ForeverMarketplaceDB = { }", MarketFile(activity: false) })
        {
            var read = TradePrices.Read(Encoding.UTF8.GetBytes(file));
            Assert.True(read.Complete);
            Assert.Empty(read.Activity);
            Assert.Null(read.ActivityProblem);
        }
        // Tilldelas globalen om senare i filen gäller den sista (som i Lua).
        var twice = TradePrices.Read(Encoding.UTF8.GetBytes("ForeverMarketplaceDB = { activity = { { t = " + A1 + ", y = \"S\", i = 5 }, }, }\nForeverMarketplaceDB = { }\n"));
        Assert.Empty(twice.Activity);
    }

    // ------------------------------------------------------------------ valideringen, regel för regel

    [Fact]
    public void TimeAndKindAreRequired()
    {
        Assert.Equal(new TradeActivityRow(A1, "S", 5, null, null, null, null, null, null, null, null, null), One($"{{ t = {A1}, y = \"S\", i = 5 }}"));
        Assert.Equal(TradeActivity.MaxTime, One($"{{ t = {TradeActivity.MaxTime}, y = \"S\", i = 5 }}").T);
        foreach (var t in new[] { "nil", "0", "-5", "1.5", "\"" + A1 + "\"", "true", (TradeActivity.MaxTime + 1).ToString(), "1e30" })
            Assert.Empty(Acts($"{{ t = {t}, y = \"S\", i = 5 }}"));
        Assert.Empty(Acts("{ y = \"S\", i = 5 }"));
        foreach (var y in new[] { "S", "B", "T", "O", "R" })
            Assert.Equal(y, One($"{{ t = {A1}, y = \"{y}\", i = 5 }}").Kind);
        foreach (var y in new[] { "nil", "\"s\"", "\"X\"", "\"\"", "\"SB\"", "\"WTS\"", "1", "true" })
            Assert.Empty(Acts($"{{ t = {A1}, y = {y}, i = 5 }}"));
        Assert.Empty(Acts($"{{ t = {A1}, i = 5 }}"));
    }

    [Fact]
    public void AGoodsRowNeedsAnItemAndAServiceRowACraftOrAnItem()
    {
        foreach (var y in new[] { "S", "B", "T" })
        {
            Assert.Empty(Acts($"{{ t = {A1}, y = \"{y}\" }}"));
            Assert.Empty(Acts($"{{ t = {A1}, y = \"{y}\", pr = \"Enchanting\", q = 3, p = 100 }}")); // en nyckel räcker inte för en vara
            foreach (var bad in new[] { "0", "-1", "1.5", "\"12843\"", "true", "{ 12843 }", (AuctionData.MaxItemId + 1).ToString() })
                Assert.Empty(Acts($"{{ t = {A1}, y = \"{y}\", i = {bad} }}"));
            Assert.Equal(AuctionData.MaxItemId, One($"{{ t = {A1}, y = \"{y}\", i = {AuctionData.MaxItemId} }}").ItemId);
        }
        foreach (var y in new[] { "O", "R" })
        {
            Assert.Empty(Acts($"{{ t = {A1}, y = \"{y}\" }}"));
            Assert.Empty(Acts($"{{ t = {A1}, y = \"{y}\", pr = \"Free text\", i = 0, sp = 20034, p = 5 }}"));
            Assert.Equal(new TradeActivityRow(A1, y, null, null, null, null, "Portal", null, null, null, null, null), One($"{{ t = {A1}, y = \"{y}\", pr = \"Portal\" }}"));
            Assert.Equal(new TradeActivityRow(A1, y, 22383, null, null, null, null, null, null, null, null, null), One($"{{ t = {A1}, y = \"{y}\", i = 22383 }}"));
            // En trasig föremålsnyckel tar bara bort föremålet när raden har en tjänstenyckel.
            Assert.Equal(new TradeActivityRow(A1, y, null, null, null, null, "Boost", null, null, null, null, null), One($"{{ t = {A1}, y = \"{y}\", pr = \"Boost\", i = -4 }}"));
        }
    }

    [Fact]
    public void TheCraftIsOnlyEverOneOfTheFixedKeys()
    {
        var keys = new[] { "Alchemy", "Blacksmithing", "Cooking", "Enchanting", "Engineering", "Leatherworking", "Mining", "Tailoring", "Lockpicking", "Portal", "Summon", "Boost" };
        Assert.Equal(keys.Order(), TradeActivity.Crafts.Order());
        foreach (var k in keys) Assert.Equal(k, One($"{{ t = {A1}, y = \"O\", pr = \"{k}\" }}").Craft);
        foreach (var bad in new[] { "\"enchanting\"", "\"ENCHANTING\"", "\"Enchanting \"", "\"Jewelcrafting\"", "\"Herbalism\"", "\"Enchanting: +15 agi, your mats, tips welcome\"", "\"\"", "7", "true", "{ \"Enchanting\" }" })
        {
            Assert.Null(One($"{{ t = {A1}, y = \"O\", pr = {bad}, i = 5 }}").Craft); // nyckeln tas bort, raden finns kvar på föremålet
            Assert.Empty(Acts($"{{ t = {A1}, y = \"O\", pr = {bad} }}"));
        }
    }

    [Fact]
    public void OptionalKeysAreDroppedOneByOneWhenTheyAreWrong()
    {
        string Row(string rest) => $"{{ t = {A1}, y = \"S\", i = 5, {rest} }}";
        // q: positivt heltal
        Assert.Equal(20, One(Row("q = 20")).Quantity);
        foreach (var bad in new[] { "0", "-3", "2.5", "\"20\"", "true", "{ 20 }", "3000000000" }) Assert.Null(One(Row($"q = {bad}")).Quantity);
        // p: heltal >= 0, 0 = uttryckligen gratis, tak 50 000 guld som för priserna
        Assert.Equal(0, One(Row("p = 0")).Price);
        Assert.Equal(150000, One(Row("p = 150000")).Price);
        Assert.Equal(AuctionData.MaxPrice, One(Row($"p = {AuctionData.MaxPrice}")).Price);
        Assert.Equal(50_000L * 10_000, AuctionData.MaxPrice);
        foreach (var bad in new[] { "-1", "1.5", "\"100\"", "true", "{ 100 }", (AuctionData.MaxPrice + 1).ToString() }) Assert.Null(One(Row($"p = {bad}")).Price);
        Assert.Null(One(Row("q = 1")).Price); // inget pris är inte gratis
        // u: bara "u", "s", "l" – och bara tillsammans med ett pris
        foreach (var u in new[] { "u", "s", "l" }) Assert.Equal(u, One(Row($"p = 10, u = \"{u}\"")).Unit);
        foreach (var bad in new[] { "\"x\"", "\"U\"", "\"per stack\"", "1", "true" }) Assert.Null(One(Row($"p = 10, u = {bad}")).Unit);
        Assert.Null(One(Row("u = \"s\"")).Unit);
        Assert.Null(One(Row($"p = {AuctionData.MaxPrice + 1}, u = \"s\"")).Unit);
        // sp: positivt heltal
        Assert.Equal(20034, One(Row("sp = 20034")).Spell);
        foreach (var bad in new[] { "0", "-1", "1.5", "\"20034\"", "true" }) Assert.Null(One(Row($"sp = {bad}")).Spell);
        // w: föremåls-id
        Assert.Equal(8831, One(Row("w = 8831")).Want);
        foreach (var bad in new[] { "0", "-1", "1.5", "\"8831\"", "{ 8831 }", (AuctionData.MaxItemId + 1).ToString() }) Assert.Null(One(Row($"w = {bad}")).Want);
        // m: "c" eller "k"
        Assert.Equal("c", One(Row("m = \"c\"")).Mats);
        Assert.Equal("k", One(Row("m = \"k\"")).Mats);
        foreach (var bad in new[] { "\"C\"", "\"your mats\"", "1", "true" }) Assert.Null(One(Row($"m = {bad}")).Mats);
        // f: båda formerna → "alliance"/"horde"
        foreach (var (raw, want) in new[] { ("A", "alliance"), ("H", "horde"), ("alliance", "alliance"), ("horde", "horde"), ("Alliance", "alliance"), ("Horde", "horde") })
            Assert.Equal(want, One(Row($"f = \"{raw}\"")).Faction);
        foreach (var bad in new[] { "\"neutral\"", "\"\"", "1", "true" }) Assert.Null(One(Row($"f = {bad}")).Faction);
        // r: samma sanering som för priserna
        Assert.Equal("pve", One(Row("r = \"pve\"")).Ruleset);
        Assert.Equal("Hardcore", One(Row("r = \"Hardcore\"")).Ruleset);
        foreach (var bad in new[] { "\"Name\\nWith newline\"", "\"<script>\"", "\"" + new string('a', 33) + "\"", "\"\"", "5" })
        {
            Assert.Null(One(Row($"r = {bad}")).Ruleset);
            Assert.Equal(TradePrices.Ruleset(LuaParser.ParseValue(bad)), One(Row($"r = {bad}")).Ruleset);
        }
        // Okända nycklar struntas i: raden är densamma med och utan dem.
        Assert.Equal(One(Row("q = 2, p = 7")), One(Row("q = 2, p = 7, z = 1, name = \"Rowseller\", [\"future key\"] = { 1, 2 }, \"loose\"")));
        // Alla tolv på en gång.
        Assert.Equal(new TradeActivityRow(A1, "T", 5, 3, 700, "l", "Tailoring", 12, 9, "k", "horde", "pvp"),
            One($"{{ t = {A1}, y = \"T\", i = 5, q = 3, p = 700, u = \"l\", pr = \"Tailoring\", sp = 12, w = 9, m = \"k\", f = \"H\", r = \"pvp\" }}"));
    }

    // ------------------------------------------------------------------ det som skickas

    [Fact]
    public void EveryActivityRowIsExactlyTwelvePositionsInTheAgreedOrder()
    {
        var read = TradePrices.Read(Encoding.UTF8.GetBytes(MarketFile()));
        Assert.True(read.Complete);
        Assert.Null(read.ActivityProblem);
        var prices = TradePrices.Select(read.Rows, null, Now);
        var acts = TradeActivity.Select(read.Activity, null, Now);
        var json = Encoding.UTF8.GetString(TradePrices.Payload("0.5.8", prices, acts));
        Assert.Equal(
            $$"""{"v":1,"source":"forever-marketplace","addon":"0.5.8","rows":[[2589,"S",500,{{P1}},null,null],[2589,"B",450,{{P2}},"alliance",null]],"activity":[{{string.Join(",", ExpectedActivity)}}]}""",
            json);
        using (var doc = JsonDocument.Parse(json))
            foreach (var row in doc.RootElement.GetProperty("activity").EnumerateArray())
            {
                Assert.Equal(12, row.GetArrayLength());
                // Positionernas typer: t tal, y sträng, i/q/p tal|null, u/pr sträng|null, sp/w tal|null, m/f/r sträng|null.
                var kinds = row.EnumerateArray().Select(e => e.ValueKind).ToArray();
                Assert.Equal(JsonValueKind.Number, kinds[0]);
                Assert.Equal(JsonValueKind.String, kinds[1]);
                foreach (var n in new[] { 2, 3, 4, 7, 8 }) Assert.Contains(kinds[n], new[] { JsonValueKind.Number, JsonValueKind.Null });
                foreach (var n in new[] { 5, 6, 9, 10, 11 }) Assert.Contains(kinds[n], new[] { JsonValueKind.String, JsonValueKind.Null });
            }
        AssertNoSecrets(json);
        // Bara annonser nya: rows är en tom lista. Inget nytt alls i activity: fältet utelämnas (kroppen som i 1.0.20).
        Assert.StartsWith("""{"v":1,"source":"forever-marketplace","addon":null,"rows":[],"activity":[[""", Encoding.UTF8.GetString(TradePrices.Payload(null, [], acts)));
        Assert.Equal(Encoding.UTF8.GetString(TradePrices.Payload("0.5.8", prices)), Encoding.UTF8.GetString(TradePrices.Payload("0.5.8", prices, [])));
        Assert.DoesNotContain("activity", Encoding.UTF8.GetString(TradePrices.Payload("0.5.8", prices, [])));
    }

    [Fact]
    public void ActivitySelectUsesItsOwnWatermarkFourteenDaysAndOneDayAhead()
    {
        TradeActivityRow R(long t, int item = 5) => new(t, "S", item, null, null, null, null, null, null, null, null, null);
        var rows = new List<TradeActivityRow>
        {
            R(Now - 15L * 86400),          // äldre än 14 dagar
            R(Now - 14L * 86400 + 60),
            R(Now - 100), R(Now - 100),    // dubblett
            R(Now - 50, 6),
            R(Now + 86400 - 5, 7),         // högst ett dygn fram
            R(Now + 86400 + 5, 8),         // längre fram än så
        };
        Assert.Equal(14, TradeActivity.MaxAgeDays);
        Assert.Equal(new[] { Now - 14L * 86400 + 60, Now - 100, Now - 50, Now + 86400 - 5 }, TradeActivity.Select(rows, null, Now).Select(r => r.T));
        // 1.0.22: raderna i överlappet bakom vattenmärket läses om – och skickas bara om de inte redan är skickade.
        Assert.Equal(new[] { Now - 100, Now - 50, Now + 86400 - 5 }, TradeActivity.Select(rows, Now - 100, Now).Select(r => r.T));
        Assert.Equal(new[] { Now - 50, Now + 86400 - 5 }, TradeActivity.Select(rows, Now - 100, Now, new[] { TradeActivity.SentKey(R(Now - 100)) }).Select(r => r.T));
        Assert.Equal(new[] { Now + 86400 - 5 }, TradeActivity.Select(rows, Now + 86400, Now).Select(r => r.T)); // bara överlappet (tre timmar)
        // Ett gammalt vattenmärke släpper inte igenom mer än 14 dagar.
        Assert.Equal(4, TradeActivity.Select(rows, Now - 300L * 86400, Now).Count);
        // Äldst först oavsett ordningen i filen.
        Assert.Equal(new[] { Now - 100, Now - 50 }, TradeActivity.Select([R(Now - 50), R(Now - 100)], null, Now).Select(r => r.T));
    }

    // ------------------------------------------------------------------ synken

    private static string LastTradeLogLine() => File.ReadAllLines(UploadLog.PathFor).Last(l => l.Contains("handel"));

    [Fact]
    public async Task PricesAndActivityGoInTheSameRequestWithSeparateWatermarks()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = s.TradeOn;
        var srv = new Server();
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };
        var key = Privacy.FileKey(file);

        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(2, report.TradeRows);         // serverns "accepted"
        Assert.Equal(4, report.TradeActivityRows); // serverns "activityAccepted"
        Assert.False(report.NothingToDo);
        var body = Assert.Single(srv.Bodies);
        using (var doc = JsonDocument.Parse(body))
        {
            Assert.Equal(new[] { "activity", "addon", "rows", "source", "v" }, doc.RootElement.EnumerateObject().Select(p => p.Name).Order().ToArray());
            Assert.Equal(1, doc.RootElement.GetProperty("v").GetInt32());
            Assert.Equal("forever-marketplace", doc.RootElement.GetProperty("source").GetString());
            Assert.Equal("0.5.8", doc.RootElement.GetProperty("addon").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("rows").GetArrayLength());
            Assert.Equal(ExpectedActivity, doc.RootElement.GetProperty("activity").EnumerateArray().Select(e => e.GetRawText()).ToArray());
        }
        AssertNoSecrets(body);
        Assert.Equal(P2, s.TradeMark[key]);
        Assert.Equal(A5, s.TradeActivityMark[key]);
        // Loggen säger bara antal – inga namn, inga meddelanden, ingen sökväg.
        Assert.Contains("ok rows=2 accepted=2 skipped=1 activity=5 activityAccepted=4 activitySkipped=1", LastTradeLogLine());
        AssertNoSecrets(File.ReadAllText(UploadLog.PathFor));
        // Vattenmärkena överlever en omstart, var för sig.
        var again = Settings.Load(Path.Combine(_tmp.FullName, "appdata"));
        Assert.Equal(P2, again.TradeMark[key]);
        Assert.Equal(A5, again.TradeActivityMark[key]);

        // Oförändrad fil: inget läses om, inget skickas.
        srv.Bodies.Clear();
        report = await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        Assert.Equal(0, report.TradeActivityRows);

        // Bara en ny annons (priserna oförändrade): rows är tom, bara den nya raden skickas, prisets vattenmärke står kvar.
        var newAct = "\n\t\t{ [\"t\"] = " + (Now - 30) + ", [\"y\"] = \"O\", [\"pr\"] = \"Portal\", [\"p\"] = 20000, [\"seller\"] = \"Rowseller\", },";
        File.WriteAllText(file, MarketFile(extraActivity: newAct));
        srv.Ok = """{"accepted":0,"skipped":0,"activityAccepted":1,"activitySkipped":0}""";
        report = await up.SyncAsync(dir, force: false);
        Assert.Equal(0, report.TradeRows);
        Assert.Equal(1, report.TradeActivityRows);
        Assert.Equal($$"""{"v":1,"source":"forever-marketplace","addon":"0.5.8","rows":[],"activity":[[{{Now - 30}},"O",null,null,20000,null,"Portal",null,null,null,null,null]]}""", Assert.Single(srv.Bodies));
        Assert.Equal(P2, s.TradeMark[key]);
        Assert.Equal(Now - 30, s.TradeActivityMark[key]);

        // Bara ett nytt pris (annonserna oförändrade): fältet activity utelämnas, annonsernas vattenmärke står kvar.
        var newPrice = "\n\t\t\t{ [\"t\"] = " + (Now - 20) + ", [\"p\"] = 1100, [\"k\"] = \"S\", },";
        File.WriteAllText(file, MarketFile(extraPrice: newPrice, extraActivity: newAct));
        srv.Bodies.Clear();
        srv.Ok = """{"accepted":1,"skipped":0}""";
        report = await up.SyncAsync(dir, force: false);
        Assert.Equal(1, report.TradeRows);
        Assert.Equal(0, report.TradeActivityRows);
        Assert.Equal($$"""{"v":1,"source":"forever-marketplace","addon":"0.5.8","rows":[[2589,"S",1100,{{Now - 20}},null,null]]}""", Assert.Single(srv.Bodies));
        Assert.Equal(Now - 20, s.TradeMark[key]);
        Assert.Equal(Now - 30, s.TradeActivityMark[key]);
        Assert.DoesNotContain("activity", LastTradeLogLine());
        AssertNoSecrets(File.ReadAllText(UploadLog.PathFor));
    }

    [Fact]
    public async Task AnOlderServerWithoutTheNewFieldsStillMarksTheActivityAsSent()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        var srv = new Server { Ok = """{"accepted":2,"skipped":0}""" }; // servern före activity: struntar i fältet
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.False(report.WillRetry);
        Assert.Equal(2, report.TradeRows);
        Assert.Equal(0, report.TradeActivityRows);
        Assert.Contains("\"activity\":[[", Assert.Single(srv.Bodies));
        var key = Privacy.FileKey(file);
        Assert.Equal(P2, s.TradeMark[key]);
        Assert.Equal(A5, s.TradeActivityMark[key]);
        Assert.Contains("activity=5 activityAccepted=0 activitySkipped=0", LastTradeLogLine());
        // … och skickas inte en gång till.
        srv.Bodies.Clear();
        await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        // Svaret tolkas likadant med och utan fälten.
        var old = JsonSerializer.Deserialize<TradeResult>("""{"accepted":3,"skipped":1}""")!;
        Assert.Equal((3, 1, 0, 0), (old.Accepted, old.Skipped, old.ActivityAccepted, old.ActivitySkipped));
        var @new = JsonSerializer.Deserialize<TradeResult>("""{"accepted":3,"skipped":1,"activityAccepted":7,"activitySkipped":2}""")!;
        Assert.Equal((3, 1, 7, 2), (@new.Accepted, @new.Skipped, @new.ActivityAccepted, @new.ActivitySkipped));
    }

    [Fact]
    public async Task ARejectedOrRateLimitedUploadMarksNeitherPricesNorActivity()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        var srv = new Server { Status = HttpStatusCode.BadRequest };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        var report = await up.SyncAsync(dir, force: false);
        Assert.Equal("bad-rows", Assert.IsType<ApiException>(report.Error).Code);
        Assert.False(report.WillRetry);
        Assert.Empty(s.TradeMark);
        Assert.Empty(s.TradeActivityMark);
        Assert.Empty(s.TradeSha);
        Assert.Equal(0, report.TradeActivityRows);

        srv.Status = HttpStatusCode.TooManyRequests; // 429: hela körningen väntar (backoff), inget markeras
        report = await up.SyncAsync(dir, force: false);
        Assert.True(report.WillRetry);
        Assert.NotNull(s.NextRetryUtc);
        Assert.Empty(s.TradeMark);
        Assert.Empty(s.TradeActivityMark);
        Assert.Empty(s.TradeSha);

        srv.Status = HttpStatusCode.OK;
        srv.Bodies.Clear();
        report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Contains("\"activity\":[[", Assert.Single(srv.Bodies)); // samma rader igen – inget gick förlorat
        Assert.Equal(P2, s.TradeMark[Privacy.FileKey(file)]);
        Assert.Equal(A5, s.TradeActivityMark[Privacy.FileKey(file)]);
        Assert.Null(s.NextRetryUtc);
    }

    [Fact]
    public async Task AtMostFiveThousandActivityRowsPerRequest()
    {
        Assert.Equal(5_000, TradeActivity.ChunkRows);
        var (dir, file) = Game();
        var sb = new StringBuilder("ForeverMarketplaceDB = {\n[\"prices\"] = { [2589] = { { t = " + P1 + ", p = 5, k = \"S\" }, }, },\n[\"activity\"] = {\n");
        for (int n = 0; n < 5_001; n++) sb.Append("{ t = ").Append(Now - 6_000 + n).Append(", y = \"S\", i = 5, seller = \"Rowseller\" },\n");
        sb.Append("},\n}\n");
        File.WriteAllText(file, sb.ToString());
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        var srv = new Server { Ok = """{"accepted":1,"skipped":0,"activityAccepted":10,"activitySkipped":0}""" };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(2, srv.Bodies.Count);
        using var first = JsonDocument.Parse(srv.Bodies[0]);
        using var second = JsonDocument.Parse(srv.Bodies[1]);
        Assert.Equal(1, first.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(5_000, first.RootElement.GetProperty("activity").GetArrayLength());
        Assert.Equal(0, second.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(1, second.RootElement.GetProperty("activity").GetArrayLength());
        Assert.Equal(20, report.TradeActivityRows);
        Assert.Equal(Now - 6_000 + 5_000, s.TradeActivityMark[Privacy.FileKey(file)]);
        foreach (var b in srv.Bodies) AssertNoSecrets(b);
    }

    [Fact]
    public async Task NothingIsReadOrSentWhenSharingIsOffOrTheGuideSwitchedItOff()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var srv = new Server();
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };

        // Samma kryssruta som för priserna – ingen egen för annonserna.
        var s = NewSettings();
        s.ShareTradePrices = false;
        SafeFs.TradeFilesAllowed = s.TradeOn;
        Assert.Null((await new Uploader(api, s).SyncAsync(dir, force: false)).Error);
        Assert.Empty(srv.Bodies);
        Assert.Empty(s.TradeActivityMark);
        Assert.Throws<SafeFsException>(() => SafeFs.ReadAllBytes(file));
        foreach (var lang in new[] { "sv", "en" })
        {
            Strings.Apply(lang);
            var preview = UploadPreview.Build(api, dir, s);
            Assert.DoesNotContain("/api/bidrag/handel", preview);
            Assert.DoesNotContain("activity", preview);
            AssertNoSecrets(preview);
        }

        // Samma funktionsflagga: guiden stänger av båda med "trade".
        s.ShareTradePrices = true;
        s.FeaturesOff = [Features.Trade];
        Assert.False(s.TradeOn);
        SafeFs.TradeFilesAllowed = true; // även om SafeFs skulle tillåta filen: funktionen är avstängd
        var report = await new Uploader(api, s).SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(0, report.TradeActivityRows);
        Assert.Empty(srv.Bodies);
        Assert.Empty(s.TradeActivityMark);
        Assert.DoesNotContain("/api/bidrag/handel", UploadPreview.Build(api, dir, s));

        // På igen: då skickas allt.
        s.FeaturesOff = [];
        Assert.True(s.TradeOn);
        await new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) }.SyncAsync(dir, force: false);
        Assert.Contains("\"activity\":[[", Assert.Single(srv.Bodies));
    }

    [Fact]
    public async Task AFileWithoutActivityBehavesExactlyLikeBefore()
    {
        var (dir, file) = Game("0.5.7");
        File.WriteAllText(file, MarketFile(activity: false));
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        var srv = new Server { Ok = """{"accepted":2,"skipped":0}""" };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };
        var key = Privacy.FileKey(file);

        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(2, report.TradeRows);
        Assert.Equal(0, report.TradeActivityRows);
        // Kroppen är tecken för tecken den som 1.0.20 skickade.
        Assert.Equal($$"""{"v":1,"source":"forever-marketplace","addon":"0.5.7","rows":[[2589,"S",500,{{P1}},null,null],[2589,"B",450,{{P2}},"alliance",null]]}""", Assert.Single(srv.Bodies));
        Assert.Equal(P2, s.TradeMark[key]);
        Assert.Empty(s.TradeActivityMark);
        var line = LastTradeLogLine();
        Assert.EndsWith("ok rows=2 accepted=2 skipped=0", line.TrimEnd());
        Assert.DoesNotContain("activity", line);

        // Oförändrad fil: inget skickas. Fil utan något nytt: "nothing-new", som förut.
        srv.Bodies.Clear();
        await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        File.WriteAllText(file, MarketFile(activity: false) + "\n-- sparad igen\n");
        await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        Assert.EndsWith("nothing-new", LastTradeLogLine().TrimEnd());

        // När addonen uppdateras och börjar skriva activity skickas raderna – första gången alla (högst 14 dagar).
        File.WriteAllText(file, MarketFile());
        srv.Ok = """{"accepted":0,"skipped":0,"activityAccepted":5,"activitySkipped":0}""";
        report = await up.SyncAsync(dir, force: false);
        Assert.Equal(5, report.TradeActivityRows);
        using var doc = JsonDocument.Parse(Assert.Single(srv.Bodies));
        Assert.Equal(0, doc.RootElement.GetProperty("rows").GetArrayLength());
        Assert.Equal(ExpectedActivity, doc.RootElement.GetProperty("activity").EnumerateArray().Select(e => e.GetRawText()).ToArray());
        Assert.Equal(A5, s.TradeActivityMark[key]);
        Assert.Equal(P2, s.TradeMark[key]);
    }

    // ------------------------------------------------------------------ "Visa vad som skickas", texterna, inställningarna

    [Fact]
    public void ThePreviewShowsTheActivityRowsButNeverNamesMessagesOrFreeText()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var s = NewSettings();
        SafeFs.TradeFilesAllowed = true;
        using var api = new ApiClient("https://guide.wow4ever.se", new Server());
        foreach (var (lang, words) in new[] { ("sv", new[] { "köper", "säljer", "byten", "tjänster", "Aldrig namn" }), ("en", new[] { "buying", "selling", "trades", "services", "Never names" }) })
        {
            Strings.Apply(lang);
            var text = UploadPreview.Build(api, dir, s);
            Assert.Contains("/api/bidrag/handel", text);
            Assert.Contains("[2589,\"S\",500,", text);
            Assert.Contains("\"addon\":\"0.5.8\"", text);
            Assert.Contains("\"activity\":[" + string.Join(",", ExpectedActivity) + "]", text); // exakt det som skickas
            foreach (var w in words) Assert.Contains(w, text);
            AssertNoSecrets(text);
        }
        // Efter en skickning visas bara det som är nytt – och utan något nytt inget activity-fält.
        s.TradeActivityMark[Privacy.FileKey(file)] = A5;
        s.TradeActivitySent[Privacy.FileKey(file)] = TradeActivity.Select(TradePrices.Read(File.ReadAllBytes(file)).Activity, null, Now).Select(TradeActivity.SentKey).ToList();
        Strings.Apply("sv");
        Assert.DoesNotContain("\"activity\":", UploadPreview.Build(api, dir, s));
    }

    [Fact]
    public void TheSettingSaysWhatIsSentNowInBothLanguages()
    {
        foreach (var (lang, words) in new[] { ("sv", new[] { "priser", "köper", "säljer", "byten", "tjänster", "namn", "meddelanden" }), ("en", new[] { "prices", "buying", "selling", "trades", "services", "names", "messages" }) })
        {
            Strings.Apply(lang);
            foreach (var w in words)
            {
                Assert.Contains(w, Strings.S("set.trade"), StringComparison.OrdinalIgnoreCase);
                Assert.Contains(w, Strings.S("set.trade.hint"), StringComparison.OrdinalIgnoreCase);
            }
            Assert.Contains("{1}", Strings.S("journal.trade.activity"));
        }
        Strings.Apply("sv");
        Assert.StartsWith("Dela priser och annonser från handelschatten", Strings.S("set.trade"));
        Strings.Apply("en");
        Assert.StartsWith("Share prices and listings from trade chat", Strings.S("set.trade"));
    }

    [Fact]
    public void TheActivityWatermarkIsItsOwnSettingAndOldSettingsFilesLoad()
    {
        var path = Path.Combine(_tmp.FullName, "appdata-old");
        Directory.CreateDirectory(path);
        // En settings.json från 1.0.20: har TradeMark men ingen TradeActivityMark.
        var s = Settings.Load(path);
        s.TradeMark["FILE"] = 123;
        s.Save();
        var text = File.ReadAllText(s.FilePath!);
        File.WriteAllText(s.FilePath!, text.Replace("\"TradeActivityMark\"", "\"TradeActivityMarkRemoved\""));
        var old = Settings.Load(path);
        Assert.Equal(123, old.TradeMark["file"]);
        Assert.Empty(old.TradeActivityMark);
        Assert.Null(TradeActivity.Mark(old, "FILE"));
        old.TradeActivityMark["FILE"] = 456;
        old.Save();
        var back = Settings.Load(path);
        Assert.Equal(456, TradeActivity.Mark(back, "file")); // skiftlägesokänsligt, som TradeMark
        Assert.Equal(123, TradePrices.Mark(back, "file"));
        Assert.True(back.ShareTradePrices); // samma kryssruta, fortfarande på som standard
    }

    // ------------------------------------------------------------------ uppgraderingen från 1.0.20

    /// <summary>
    /// Inställningarna som 1.0.20 lämnade dem efter att ha hanterat <paramref name="file"/>: filens sha och prisernas
    /// vattenmärke är satta, men inget om annonsloggen – och settings.json saknar de nya nycklarna helt.
    /// </summary>
    private Settings SettingsLeftBy120(string file)
    {
        var dir = Path.Combine(_tmp.FullName, "appdata");
        var s = NewSettings();
        var key = Privacy.FileKey(file);
        s.TradeSha[key] = ApiClient.Sha256Hex(File.ReadAllBytes(file));
        s.TradeMark[key] = P2;
        s.Save();
        var json = File.ReadAllText(s.FilePath);
        Assert.Contains("\"TradeActivitySha\"", json);
        File.WriteAllText(s.FilePath, json.Replace("\"TradeActivitySha\"", "\"Unknown1\"").Replace("\"TradeActivityMark\"", "\"Unknown2\""));
        var old = Settings.Load(dir);
        old.UploadHotfix = false; old.UploadCreatureCache = false; old.UploadShots = false; old.ShareAuctionPrices = false;
        Assert.Empty(old.TradeActivitySha);
        Assert.Empty(old.TradeActivityMark);
        Assert.Equal(P2, old.TradeMark[key]);
        return old;
    }

    private static int LogLines() => File.Exists(UploadLog.PathFor) ? File.ReadAllLines(UploadLog.PathFor).Count(l => l.Contains("	handel	")) : 0;

    [Fact]
    public async Task AFileAlreadyHandledBy120GivesItsActivityOnTheFirstSyncWithoutChanging()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var stamp = File.GetLastWriteTimeUtc(file);
        var s = SettingsLeftBy120(file);
        SafeFs.TradeFilesAllowed = s.TradeOn;
        var key = Privacy.FileKey(file);
        var sha = s.TradeSha[key];
        var srv = new Server { Ok = """{"accepted":0,"skipped":0,"activityAccepted":5,"activitySkipped":0}""" };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        // (1) Filen är oförändrad sedan 1.0.20 – annonserna skickas ändå, priserna skickas inte om.
        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Equal(5, report.TradeActivityRows);
        Assert.Equal(0, report.TradeRows);
        Assert.Equal($$"""{"v":1,"source":"forever-marketplace","addon":"0.5.8","rows":[],"activity":[{{string.Join(",", ExpectedActivity)}}]}""", Assert.Single(srv.Bodies));
        AssertNoSecrets(srv.Bodies[0]);
        Assert.Equal(A5, s.TradeActivityMark[key]);
        Assert.Equal(P2, s.TradeMark[key]);
        Assert.Equal(sha, s.TradeSha[key]);
        Assert.Equal(sha, s.TradeActivitySha[key]);
        Assert.Equal(stamp, File.GetLastWriteTimeUtc(file));

        // (2) Nästa körning med samma innehåll: inget läses (ingen ny loggrad) och inget skickas – även efter omstart.
        srv.Bodies.Clear();
        int lines = LogLines();
        report = await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        Assert.Equal(0, report.TradeActivityRows);
        Assert.Equal(lines, LogLines());
        var restarted = Settings.Load(Path.Combine(_tmp.FullName, "appdata"));
        restarted.UploadHotfix = false; restarted.UploadCreatureCache = false; restarted.UploadShots = false; restarted.ShareAuctionPrices = false;
        Assert.Equal(sha, restarted.TradeActivitySha[key]);
        await new Uploader(api, restarted) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) }.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        Assert.Equal(lines, LogLines());
    }

    [Fact]
    public async Task ARejectedFirstActivityUploadAfterTheUpgradeIsTriedAgain()
    {
        var (dir, file) = Game();
        File.WriteAllText(file, MarketFile());
        var s = SettingsLeftBy120(file);
        SafeFs.TradeFilesAllowed = true;
        var key = Privacy.FileKey(file);
        var srv = new Server { Status = HttpStatusCode.BadRequest };
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        await up.SyncAsync(dir, force: false);
        Assert.Empty(s.TradeActivitySha); // 4xx: annonsloggen räknas inte som genomgången
        Assert.Empty(s.TradeActivityMark);
        srv.Status = HttpStatusCode.OK;
        srv.Bodies.Clear();
        await up.SyncAsync(dir, force: false);
        Assert.Contains("\"rows\":[],\"activity\":[[", Assert.Single(srv.Bodies));
        Assert.Equal(A5, s.TradeActivityMark[key]);
        Assert.Equal(s.TradeSha[key], s.TradeActivitySha[key]);
    }

    [Fact]
    public async Task AFileWithoutActivityAlreadyHandledBy120SendsNothingAndIsReadOnlyOnce()
    {
        var (dir, file) = Game("0.5.7");
        File.WriteAllText(file, MarketFile(activity: false));
        var s = SettingsLeftBy120(file);
        SafeFs.TradeFilesAllowed = true;
        var key = Privacy.FileKey(file);
        var srv = new Server();
        var api = new ApiClient("https://guide.wow4ever.se", srv) { Key = "k" };
        var up = new Uploader(api, s) { TradeNow = () => DateTimeOffset.FromUnixTimeSeconds(Now) };

        // (3) Första körningen läser filen en gång (loggraden "nothing-new"), hittar ingen annonslogg och skickar inget.
        int lines = LogLines();
        var report = await up.SyncAsync(dir, force: false);
        Assert.Null(report.Error);
        Assert.Empty(srv.Bodies);
        Assert.Equal(lines + 1, LogLines());
        Assert.EndsWith("nothing-new", LastTradeLogLine().TrimEnd());
        Assert.Equal(s.TradeSha[key], s.TradeActivitySha[key]);
        Assert.Empty(s.TradeActivityMark);
        Assert.Equal(P2, s.TradeMark[key]);

        // … och sedan läses den inte igen förrän den ändras.
        for (int n = 0; n < 3; n++) await up.SyncAsync(dir, force: false);
        Assert.Empty(srv.Bodies);
        Assert.Equal(lines + 1, LogLines());
    }
}
