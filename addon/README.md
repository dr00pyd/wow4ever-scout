# ForeverScout (addon)

ForeverScout samlar in data om WoW: Forever-världen medan du spelar: var NPC:er står, vad tränare lär ut, vad försäljare säljer, quests, malmådror och örter, loot och flygpunkter. Datan laddas upp till [guide.wow4ever.se](https://guide.wow4ever.se/bidra) och visas i Forever-guiden. Ett nytt fynd syns direkt som Rapporterad och blir bekräftat när en betrodd spelare, två spelare från olika IP eller tre spelare har sett samma sak.

- Spel: WoW: Forever (klient 1.60.x, `## Interface: 16001`)
- Version: 1.0.32
- Filformat: `docs/briefs/SCOUT-KONTRAKT.md` §1 (`ForeverScoutDB`, `v = 1`)

## Installation

**Med ForeverScout-klienten (rekommenderas):** klienten installerar och uppdaterar addonen själv och laddar upp datan så fort spelet sparat filen (vid /reload, karaktärsbyte, utloggning och avslut).

**Manuellt:**
1. Kopiera mappen `ForeverScout` till `World of Warcraft\_forever_\Interface\AddOns\`, så att du får `...\AddOns\ForeverScout\ForeverScout.toc`.
2. Starta spelet och kontrollera att **ForeverScout** är ikryssad i addonlistan på karaktärsvalsskärmen.
3. Spela som vanligt. Datan sparas när du loggar ut eller skriver `/reload`, i
   `World of Warcraft\_forever_\WTF\Account\<KONTO>\SavedVariables\ForeverScout.lua`.
4. Ladda upp filen med klienten eller dra och släpp den på guide.wow4ever.se/bidra.

Mappen innehåller två TOC-filer. Forever läser `ForeverScout_Forever.toc` och `ForeverScout.toc` är reserv. Båda är likadana.

## Kommandon

| Kommando | Vad det gör |
|---|---|
| `/scout` | Visar status: antal poster per typ och den senaste posten |
| `/scout help` | Visar hjälpen |
| `/scout about` | Från 1.0.53: öppnar ett litet fönster om addonen: vad den gör, hur många fynd och bilder kontot har samlat, om appen Forever Scout är ansluten, och adressen där appen hämtas (går att markera och kopiera) |
| `/scout char on` / `off` | `off` slutar samla in för **den här** karaktären och tar bort den ur filen – även framstegen (klarade och pågående uppdrag, recept, väskor), som annars samlas in som standard. `on` slår på igen, plus det valfria tillägget med klass, ras, nivå och yrken (av som standard) |
| `/scout lang sv` / `en` / `auto` | Väljer språk för addonens meddelanden. `auto` följer spelets språk, och eftersom det inte finns någon svensk WoW-klient blir det engelska |
| `/scout reset` | Tömmer insamlad data. Du måste bekräfta med `/scout reset confirm` |
| `/scout sync` | Sparar nu (laddar om gränssnittet med /reload) så att klienten laddar upp direkt |
| `/scout tipsa` / `/scout share` (`grupp` / `guild`) | Från 1.0.12: skriver **en** rad om Forever Scout i gruppens chatt (instansgrupp, raid eller party), annars i guildens. `tipsa` skriver på svenska med länken guide.wow4ever.se/scout, `share` på engelska med guide.wow4ever.se/en/scout, oavsett addonens språk. Bara när du själv skriver kommandot, högst en gång per minut |
| `/scout bild` / `/scout shot` | Från 1.0.20 (beta): tar en skärmbild av ditt mål om det är en NPC, annars NPC:n under muspekaren, annars objektet under muspekaren. Gränssnittet göms medan bilden tas och visas igen direkt efteråt (senast efter 2 sekunder). Bilden antecknas i filen (`shots`) så att Forever Scout-klienten kan ladda upp just den bilden till rätt sida. Spelare och husdjur vägras. Finns också som tangent: Tangentbindningar → AddOns → Forever Scout → "Ta bild av målet" |
| `/scout tips` (`on` / `off`) | Från 1.0.25: slår av eller på raden "Guiden saknar bild – /scout bild (+5 p)" i spelets tooltip (på som standard, per karaktär). Raden visas på NPC:er som guiden ännu inte har någon bild av (listan `ShotList.lua` följer med addonen och byggs med `scripts/build-addon-shotlist.mjs` vid släpp) och som du inte redan har fotat. Aldrig i strid, aldrig på spelare eller husdjur. Från 1.0.27: listan byggs vid varje addonsläpp ur guidens databas och räknar även bilder som väntar på granskning; är listan äldre än en vecka står det "Guiden saknar kanske bild"; laddades listan inte (en ny fil efter `/reload` – spelet läser nya filer först vid omstart) visas ingen rad alls, och addonen säger en gång att spelet ska startas om |
| `/scout ah` / `/scout ah off` / `on` | Från 1.0.38: `/scout ah` visar vad som lästs i auktionshuset (per hus: antal priser, antal varor med prisdjup och när hela huset senast lästes). `off` stänger av läsningen för **hela kontot** och tar bort det som samlats ur filen; `on` slår på igen. På som standard |
| `/scout log on` / `off` | För testare: en rad i chatten för varje post som sparas |
| `/scout debug` | Visar antal fel som har fångats under sessionen (för felrapporter) |
| `/scout test` | Diagnostik: vad spelet låter addonen läsa om målet just nu, och (från 1.0.11) antal karaktärer i `chars`, antal klarade quests och yrken för den här karaktären samt vilka quest- och yrkes-API:er klienten har. Inga namn och inget id skrivs ut |

Addonen skriver inget i chatten om du inte själv skriver ett kommando – utom vid inloggning och `/reload`: en rad om att den är igång och (från 1.0.26) en rad med kvittot på den senaste uppladdningen, samt (från 1.0.38) **en** rad första gången du öppnar auktionshuset: "Forever Scout läser auktionshusets priser … /scout ah off stänger av". Den skriver aldrig i andras chatt utom med `/scout tipsa`. Fel fångas och visas aldrig som felrutor.

## 1.0.53: fönstret om addonen

Nytt fönster (`About.lua`) för den som har fått addonen utan appen, till exempel från en addonsajt. Det säger vad addonen gör, vad kontot har samlat, att bilder tas med `/scout bild`, att fynd ger poäng på topplistan, och att appen Forever Scout (Windows, Mac, Linux) behövs för att något ska laddas upp av sig självt. Fönstret öppnas med `/scout about` (från 1.0.54 bara det engelska ordet; 1.0.53 tog också `/scout om`), och en gång per karaktär vid inloggning så länge appen aldrig har laddat upp för kontot (inget kvitto i `Receipt.lua`). Aldrig i strid. Går fönstret inte att rita skrivs samma text i chatten för kommandot, och ingenting alls vid inloggning.

## 1.0.52: auktionshuset läses inte längre

Läsningen av auktionshuset (1.0.38–1.0.51) är borttagen: den var långsam och fick spelet att hacka. `Auction.lua` och `DepthList.lua` är borta, inga auktionshändelser lyssnas på, och priser som de äldre versionerna sparade tas bort ur filen vid inloggning. `/scout ah` svarar bara att läsningen är borttagen. Allt nedan om auktionshuset beskriver de äldre versionerna.

## 1.0.38 i korthet: auktionshusets priser (borttaget i 1.0.52)

Addonen läser nu själv auktionshusets priser, så att guidens prisgrafer får data utan att du behöver Auctionator. Allt ligger i `Auction.lua`; varulistan för prisdjup i `DepthList.lua`.

- **Lyssnar alltid.** Varje gång bläddringslistan i auktionshuset fylls – av dig, av ett annat tillägg eller av Forever Scout – läses raderna: föremål, variant, lägsta pris per styck, antal och tiden.
- **Egen genomgång högst en gång per dag och hus.** När du öppnar auktionshuset och huset inte har lästs i sin helhet i dag väntar addonen 5 sekunder. Har varken du eller något annat tillägg frågat något under tiden skickar den en tom bläddring och begär fler rader tills allt är läst. Den tomma bläddringen fyller bläddringslistan i Köp-fliken med hela huset och skulle ersätta det du tittar på – därför startar en egen genomgång **bara så länge varken du eller något annat tillägg har skickat någon fråga till auktionshuset under besöket**. Har du sökt, rullat i en lista, köpt, bjudit, sålt eller avbrutit en auktion görs ingen egen genomgång förrän du öppnar auktionshuset nästa gång. *Hel genomgång* betyder: en bläddring utan sökord, nivågräns och klassfilter och med alla kvaliteter ikryssade, läst till slutet – addonens egen, eller en sådan som du eller ett annat tillägg gjorde medan addonen lyssnade (då gör den ingen egen).
- **Du går alltid före.** Söker du eller ett annat tillägg något – eller rullar du i en lista, köper, bjuder, säljer eller avbryter en auktion – avbryts addonens arbete direkt. Efter det startar ingen egen genomgång under resten av besöket; prisdjupet (en sökning per vara) fortsätter först när det varit tyst i 20 sekunder, och lyssnandet gäller alltid. En genomgång som avbryts av något annat börjar om – efter en strid, eller 20 sekunder efter att listan slutat ge nya rader eller servern slängt frågan fem gånger i rad – men addonen påbörjar högst tre genomgångar per besök. Medan den egna genomgången pågår fylls bläddringslistan i Köp-fliken med hela huset – det är samma lista spelet visar; rullar du i just den listan avbryts inget, och det räknas inte som att du använt auktionshuset.
- **Prisdjup.** För de ~200 mest omsatta handelsvarorna (`DepthList.lua`, byggs med `scripts/build-addon-depthlist.mjs` ur guidens försäljningsstatistik) söker addonen en vara i taget när genomgången är klar, har gett upp eller inte får göras under besöket: prisnivåerna (pris per styck och antal, sammanslagna per pris), högst 40 per vara. Bara varor som setts till salu i dag, högst en gång per vara och dag. Klickar du själv på en sådan vara läses svaret också.
- **Hänsyn.** En fråga i taget och bara när spelet säger att kön är ledig (`IsThrottledMessageSystemReady`), aldrig i strid, och aldrig ett fel ut till dig. Ingen fråga upprepas för evigt: en genomgång som tre gånger i rad inte ger några nya rader ges upp, liksom en fråga som servern slänger fem gånger i rad. Saknar klienten något som behövs (t.ex. `hooksecurefunc`, så att andras frågor inte går att upptäcka) gör addonen inget eget arbete – då lyssnar den bara.
- **Aldrig säljare.** Säljarnas namn (`owners`), budgivare och auktions-id läses aldrig, och inget om dina egna auktioner sparas som ditt.
- **Av/på:** `/scout ah off` (hela kontot; tar bort det som samlats), `/scout ah on`, `/scout ah` för status.

## 1.0.32 i korthet

- Samma som 1.0.31, men raden om questloggens funktioner i `/scout test` är omskriven (`quest log: entries y, …`).

## 1.0.31 i korthet

- **Questloggen** (`chars[<id>].a`): vilka uppdrag din karaktär har i loggen just nu och hur långt målen har kommit,
  så att guiden kan visa "◐ 4/10" och "Klar att lämna in" bredvid "✓ Gjord" på /uppdrag, kartorna, NPC-sidorna och
  levelingtavlan – bara för dig när du är inloggad. Bara uppdrags-id och tal, aldrig titlar eller måltexter.
- `/scout test` visar `active=<antal>` och vilka questlogg-API:er spelet har.

## 1.0.30 i korthet

- `/scout tips` speglas i kontots fil (`ForeverScoutDB.tipsOff = true` när tipsen är avstängda, annars inget fält).
  Klienten 1.0.19 läser bara kontots fil och hämtar den dagliga bildlistan (`ShotList.lua`) bara när tipsen är på.
  Tipsen är per karaktär; det är den senast inloggade karaktärens val som speglas.
- Klienten 1.0.19 skriver om `ShotList.lua` ungefär en gång per dygn med färska NPC-id:n (samma format som den
  medskickade listan, bara heltal och datum). Spelet läser den vid nästa inloggning eller `/reload`.

## 1.0.28–1.0.29 i korthet

- Tal som inte är ändliga (NaN, ±inf) sparas aldrig – klienten kunde inte läsa en sådan fil.
- Vid 3 000 mobs ger den mob plats som ändrats för längst sedan (förr sparades inga nya).
- `/scout bild`: namnen över huvudena stängs av även i strid; vänliga namnskyltar i strid (andra spelares namn, går
  inte att stänga av där) ger ingen bild; bilden tas som JPEG; slår ett annat addon på namnen igen tas ingen bild; ett
  mål under muspekaren måste ligga inom den del av skärmen som sparas; ett svar upp till 10 s efter bilden räknas.
- NPC-namn räknas i tecken (högst 80), inte byte – kyrilliska och asiatiska namn nekades förut.

## Kvittot (1.0.26)

Addonen kan bara läsa filer som spelet laddar vid inloggning och `/reload`. Därför skriver Forever Scout-klienten (från 1.0.18) efter varje lyckad uppladdning en liten fil i addonens egen mapp, `Receipt.lua`, som står i båda `.toc`-filerna före `ForeverScout.lua`:

```lua
ForeverScoutReceipt = { v = 1, t = 1794503193, finds = 12, shots = 1, pending = 40, pendingFinds = 3 }
-- v = formatversion, t = unixtid när uppladdningen blev klar, finds = poster och shots = bilder som servern tog emot,
-- pending/pendingFinds = poäng och fynd som väntar på att en spelare till bekräftar (utelämnas om servern inte skickar dem)
```

- Vid inloggning säger addonen en rad: "Senast skickat för 3 min sedan: 12 fynd och 1 bild(er) mottagna. 40 poäng väntar på att en spelare till bekräftar (3 fynd)." Samma kvitto sägs bara en gång per karaktär (`ForeverScoutOpt.rcpt`, sparas per karaktär och laddas aldrig upp); `/scout` visar det alltid.
- Kvittot gäller alltid uppladdningen **före** den här inloggningen – filen läses när gränssnittet laddas, och klienten skriver den först när den nya uppladdningen är klar.
- Filen innehåller bara heltal som klienten själv skriver. Addonen kontrollerar ändå varje värde (tal, heltal, inte negativt) och ignorerar allt annat, liksom ett kvitto som är äldre än 30 dagar eller har en annan formatversion.
- Mappen levereras med en tom standardfil (bara kommentarer), så att spelet inte klagar på att filen saknas. Den **ska följa med i addon-zip:en**. Klienten behåller ett befintligt kvitto när addonen uppdateras.
- Uppdateras addonen från 1.0.25 medan spelet är igång räcker `/reload` troligen inte för den nya filen (WoW letar som regel upp nya filer först vid start – inte provat i Forever): addonen fungerar ändå, men kvittot visas då först efter att spelet startats om.

## Vad som sparas

Positioner sparas som kart-id (UiMapID) plus x/y i procent och tas när ett fönster öppnas, alltså när du står vid NPC:n eller objektet. Ingen position sparas i instanser, under flygtur eller i fordon.

| Typ | Innehåll |
|---|---|
| NPC:er | creature-id, namn, undertitel (t.ex. "Mage Trainer"), nivå, reaktion mot dig (vänlig/neutral/fientlig), din fraktion, roller (tränare, försäljare, quest, gossip, flyg, värdshusvärd, reparation) och upp till 50 positioner. Från 1.0.5 även max-HP och max-mana per nivå (`hp`/`mp`) |
| Tränare | typ (class, profession, pet, weapon, riding) och tjänster: spell-id, namn, rank, kostnad, nivåkrav och yrkeskrav. Alla tjänster läses, även de som ditt filter döljer, och sedan återställs filtret |
| Försäljare | föremål-id, pris, antal per köp, begränsat lager och alternativ valuta. Från 1.0.5: valutan som en sorterad sträng (`"20558:3,c392:10"` = 3 st föremål 20558 och 10 currency 392), alla varor läses även om ditt filter döljer några (filtret återställs), och `rr` = försäljarens reaktion mot dig (6+ = honored eller bättre, priset kan ha ryktesrabatt) |
| Quests | quest-id, titel, nivå, givare och avslutare (NPC- eller objekt-id), position vid givaren, mål och belöningar (föremål, valbara föremål, pengar, XP). Från 1.0.5 även din nivå (`pl`) bredvid XP och pengar, eftersom de beror på den |
| Objekt | gameobject-id, namn (t.ex. "Copper Vein") och upp till 50 positioner. Från 1.0.5 även läsbara objekt (skyltar, böcker – bara platsen, aldrig texten) och objekt som interaktionstangenten pekar på (soft interact, utanför strid) |
| Loot | källa (`src`) med id, föremål med antal, och pengar. Högst 2 000 poster, och de äldsta tas bort först. Källorna:<br>`npc`, `object` och `item` är vanlig loot från en varelse, ett objekt eller en behållare.<br>`skin`, `mine` och `herb` är flåning, gruvdrift och örtplockning av en *varelse* (id = varelsens id). Malmådror och örter är objekt och förblir `object`.<br>`fish` är fiske (id = kartans uiMapID, plus position `m`/`x`/`y`).<br>Från 1.0.5: `pick` (fickstöld, id = varelsen), `dis` (förtrollningsupplösning, id = föremålet) och `boss` (loot vars källa spelet döljer i en instans, kopplad till ett vunnet encounter, id = encounter-id).<br>Varje (källa, typ) räknas en gång per session, så vanlig loot, flåning och fickstöld av samma kropp blir olika poster utan att den ena blockerar den andra.<br>Från 1.0.5 har varje post också `h` (en kort tagg för kroppen, se integritet), `grp` (du var i grupp), `pf` (din fraktion) och föremålens slumpsuffix (`s`). Loot sparas inte när latensen är över 300 ms |
| Flygpunkter | nod-id, namn och position (den flygpunkt du står vid). Från 1.0.5 även priset till varje nåbar flygpunkt (`c`) och flygmästarens reaktion mot dig (`rr`) |
| Kills (från 1.0.5) | varelser du (eller din grupp) taggat och som dog medan de var ditt mål: creature-id, kroppens tagg `h`, dagen, om liket hade loot (`loot`) och `grp`. Ger nämnaren för dropchansen. Högst 3 000, äldsta först bort |
| Mobs (från 1.0.4) | NPC:er du bara tittar på (mål eller muspekare, utanför strid): creature-id, namn, nivåintervall, reaktion mot dig, din fraktion, klassificering (normal, elit, sällsynt, sällsynt elit, världsboss) och varelsetyp (som tal). **Ungefärligt område** = *din* position när du såg den, aldrig mobens. Ett nytt område sparas bara om det ligger mer än 5 kart-% från ett sparat område på samma karta, högst 8 per mob, och tiden avrundas till dagen. Högst 3 000 mobs. Från 1.0.5 även **exakta platser** (`e`) när du står inom ~10 yards (interaktionsavstånd) från en mob som ingen annan taggat, utanför strid (högst 8 per mob, dagen utan klockslag), och max-HP/mana per nivå |
| Brevlådor (från 1.0.4) | position när du öppnar en brevlåda (och objektets id om spelet ger det). Högst 300, en per brevlåda |
| Roller (från 1.0.4) | auktionsförrättare, stallmästare och andeläkare läggs till som roller på NPC:n när du öppnar deras fönster. Från 1.0.5 även värdshusvärd (när du binder hemsten), stridsmästare, talangåterställning och vapenrocksförsäljare |
| Bilder (från 1.0.20) | `shots`: en rad per bild du tagit med `/scout bild` – `k` (`npc` eller `object`), `id` (creature- eller gameobject-id; saknas för objekt när spelet inte ger id:t), `n` (NPC:ns eller objektets namn), `t` (unixtid när spelet sparade bilden), din position `m`/`x`/`y` (ingen i instanser) och `c` (en slumpkod på 8 tecken som klienten och servern parar ihop bilden med). Högst 100, äldsta först bort; töms inte av `/scout reset`. Från 1.0.27 även `shotIds`: id:n på alla NPC:er du har fotat (en sträng `"12,34"`, högst 5 000, äldsta först bort), så att bildraden i tooltipen inte kommer tillbaka när en bild har fallit ur `shots`. Klienten och servern läser inte fältet. Själva bilden ligger i spelets `Screenshots`-mapp – addonen läser den aldrig. Skärmbilder du tar själv (Print Screen) antecknas aldrig |
| Auktionshusets priser (från 1.0.38) | `ah.h["<realm>|<a/h/n>"]` – ett auktionshus per realm och fraktion (`a` Alliance, `h` Horde, `n` det neutrala; högst 4 hus). Per hus: `p[<föremåls-id>] = "<variant>:<lägsta pris per styck i koppar>:<antal till salu>:<tid i hela minuter>"`, flera varianter åtskilda med `;` (variant = `itemSuffix` ur spelets radnyckel, 0 = ingen; högst 60 per föremål, högst 40 000 priser per hus, äldsta först bort; allt äldre än 7 dagar gallras). `d[<föremåls-id>] = "<minut>:<1 = hela prislistan lästes, annars 0>:<antal i det som lästes>|<pris>:<antal>,…"` – prisnivåerna för varorna i `DepthList.lua`, högst 40 nivåer. `full`/`fullN`/`fullBy` = när huset senast lästes i sin helhet, antal rader och om det var addonens egen genomgång (`own`) eller din/ett annat tilläggs bläddring (`seen`); `t` = senaste ändringen; `n` = antal priser. Dessutom `ahOff` (avstängt) och `ahSaid` (raden i chatten har visats). **Realmens namn sparas här och bara här** – ett pris säger inget utan sitt auktionshus |
| Huvud | formatversion, addonversion, spelets build, spelets språk, ett slumpat installations-id och `seq` (en räknare som ökar för varje ny post, så att klienten vet vad som redan är uppladdat) |

### chars (1.0.11): din egen karaktärs framsteg

Från 1.0.11 sparar addonen vilka quests **din** karaktär har klarat och vilka recept den kan, så att webbplatsen kan visa dina framsteg. Karaktären känns bara igen på den numeriska delen av dess GUID (`Player-<realm>-<HEX>` → `tonumber(HEX, 16)`, t.ex. `002F7E1E` → `3112478`), samma tal som karaktärens `id` i Blizzards Profile API. Inget namn, ingen realm, ingen guild och inte GUID:en själv.

```lua
ForeverScoutDB.chars = {
  ["3112478"] = {                 -- karaktärens id som decimal sträng
    lvl = 24, cls = "PRIEST",     -- UnitLevel("player"), klasstoken ur UnitClass("player")
    at = 1794503193,              -- time() när posten senast ändrades
    q = "102,118,122,131",        -- klarade quest-id:n, stigande, kommaseparerade ("" = inga), högst 20 000
    qAt = 1794503193,             -- time() när q senast lästes och ändrades (oförändrad lista: högst en gång per dygn)
    prof = {                      -- bara yrken vars fönster du har öppnat, högst 12
      ["Tailoring"] = { r = 97, m = 150, s = "2385,2387,3914", at = 1794503193 },
      -- nyckel = yrkets namn som spelet visar det; r = rank, m = max, s = kända recepts SPELL-id:n stigande, högst 2 000
    },
    bags = "16,8:4496,8:4496,6:805,0", -- 1.0.19: väskorna i ordning (ryggsäcken, bag 1–4): platser[:väskans föremåls-id], 0 = tom plats
    bAt = 1794503193,             -- 1.0.19: time() när väskornas storlek senast ändrades
    a = "33:4/10;2/5,783=c,5545=f", -- 1.0.31: questloggen, id stigande, "<id>[=c|=f][:<har>/<behöver>[;…]]" ("" = tom logg), högst 35 uppdrag och 10 mål
    aAt = 1794503193,             -- 1.0.31: time() när loggen senast ändrades (ökar alltid)
  },
}
```

- **Quests** läses ur `GetQuestsCompleted()` (`{ [questID] = true }`), annars `C_QuestLog.GetAllCompletedQuestIDs()`: 5 s efter första `PLAYER_ENTERING_WORLD`, 2 s efter `QUEST_TURNED_IN` och vid `PLAYER_LOGOUT`. Ett tomt svar (data inte laddad) ersätter aldrig en sparad lista.
- **Recept** läses när yrkesfönstret öppnas eller ändras (`TRADE_SKILL_SHOW`/`TRADE_SKILL_UPDATE`/`TRADE_SKILL_LIST_UPDATE`, för Classic-crafts som Enchanting `CRAFT_SHOW`/`CRAFT_UPDATE`), 0,5 s efter händelsen. Classic: `GetTradeSkillLine()` + `GetTradeSkillInfo(i)` (rubriker hoppas över) + spell-id ur `GetTradeSkillRecipeLink(i)` (`enchant:`/`spell:`), crafts via `GetCraftDisplaySkillLine()` och `GetCraftRecipeLink(i)`/`GetCraftItemLink(i)`. Mainline: `C_TradeSkillUI.GetBaseProfessionInfo()`/`GetChildProfessionInfo()` + `GetAllRecipeIDs()` där `GetRecipeInfo(id).learned` (recept-id = spell-id). En rad som bara har en föremålslänk hoppas över – inget gissas. Någon annans länkade yrke, ett gilleyrke och NPC-tillverkning sparas aldrig. Crafts utan skill line (Beast Training) hoppas över.
- **Filter:** när fönstret är filtrerat (sökruta, "har material", underklass/plats-filter eller en ihopfälld rubrik) läggs nya recept bara till; listan krymper aldrig. En ofiltrerad lista ersätter den sparade bara om den inte är kortare – eller om ranken har sjunkit (yrket har lärts om).
- **Väskor** (1.0.19) läses med `C_Container.GetContainerNumSlots(0–4)` (annars `GetContainerNumSlots`) och väskans föremåls-id med `GetInventoryItemID("player", ContainerIDToInventoryID(i))`: 2 s efter `BAG_UPDATE`/`BAG_CONTAINER_UPDATE`/`PLAYERBANKSLOTS_CHANGED` (många händelser i rad ger en läsning), 5 s efter `PLAYER_ENTERING_WORLD` och vid `PLAYER_LOGOUT`. Bara antal platser och vilket föremål väskan är – aldrig innehållet och aldrig banken. En storlek som spelet döljer (secret value) eller en ryggsäck med 0 platser (inte laddad än) ändrar ingenting. Webbplatsen visar dem bara för dig på Marknadens väsksida ("din minsta väska har 6 platser – en 12-platsväska kostar …").
- **Questloggen** (1.0.31) läses med `GetNumQuestLogEntries()`/`GetQuestLogTitle(i)` (rubriker hoppas över; `=c` = klar att lämna in, `=f` = misslyckad) och målen med `C_QuestLog.GetQuestObjectives(id)`, annars `GetQuestLogLeaderBoard(j, i)` (talen ur texten, ett mål utan tal blir 0/1 eller 1/1): 2 s efter `QUEST_LOG_UPDATE`/`QUEST_REMOVED` och vid `PLAYER_LOGOUT`. Ingenting läses före sessionens första `QUEST_LOG_UPDATE` (en tom logg vid inloggning kan vara oladdad). En hopfälld rubrik döljer sina uppdrag: ett sparat uppdrag behålls så länge `C_QuestLog.IsOnQuest` inte säger nej. Ett avbrutet uppdrag saknas i nästa läsning.
- **Kostnad:** ingenting i strid (arbetet skjuts upp till `PLAYER_REGEN_ENABLED`), debounce på alla händelser, och `seq` ökar bara när posten faktiskt ändras – en oförändrad fil laddas inte upp igen. Högst 50 karaktärer; den som ändrades för längst sedan tas bort. `/scout reset` tömmer även `chars`.

**Valfritt (`/scout char on`):** klass, ras, nivå, yrken med färdighetsnivå och inlärda recept (spell-id). Det är avstängt som standard, och du väljer per karaktär.

**Din egen karaktärs framsteg (`chars`, 1.0.11):** klarade quests och recept samlas in för alla som standard (beslut 2026-11-12) – bara karaktärens id-nummer, inga namn, och sajten visar det bara för dig när du är inloggad. `/scout char off` stänger av det för karaktären och tar bort posten ur filen; `/scout char on` slår på det igen.

## Vad som INTE sparas (integritet)

- Inga karaktärsnamn, inget kontonamn, ingen guild och inga namn på andra spelare. Realmens namn sparas bara som nyckel för auktionshusets priser (från 1.0.38, se ovan) – ingen annan post bär realm, och `/scout ah off` tar bort även den.
- Auktionshuset (från 1.0.38): bara föremål, variant, pris per styck, antal och tid. **Aldrig säljarnas namn**, aldrig budgivare, aldrig auktions-id, och inget som säger vilka auktioner som är dina. Din egen karaktär (`chars`, 1.0.11) känns bara igen på GUID:ens numeriska del.
- Inga fullständiga GUID:er. Bara creature-, objekt- eller föremåls-id:t (fält 6) sparas. Addonen försöker inte ta reda på server, layer eller shard.
- Från 1.0.5 får loot och kills en **tagg** (`h`, 8 hex-tecken): en 32-bitars hash av kroppens GUID med ett salt per version. Den används bara för att servern ska räkna samma lik en gång när flera i en grupp laddar upp det. En GUID innehåller långt mer än 32 bitar (server, instans, zon, spawn-id), så otaliga GUID:er ger samma tagg – den går inte att räkna tillbaka till GUID:en, och GUID:en sparas aldrig. Föremålets unika id i länken läses aldrig, bara slumpsuffixet.
- Ingen chatt, ingen combat log, inga positioner i instanser och ingen spårning av var du rör dig. En exakt position sparas bara när du själv öppnar ett fönster, står vid ett objekt eller (från 1.0.5) står precis bredvid en mob. Systemmeddelanden (`CHAT_MSG_SYSTEM`) jämförs från 1.0.5 bara med spelets egna berusningstexter ("You feel drunk" …), så att inga nivåer sparas medan du är berusad – inget ur meddelandena sparas. Från 1.0.33 jämförs lootraderna (`CHAT_MSG_LOOT`) bara med spelets egen text för föremål som läggs i *din* väska ("You receive item: …", `LOOT_ITEM_PUSHED_SELF`), och bara från 1 s före till 4 s efter att du lämnar in en quest: föremålets id sparas på questen (`got`) – så syns föremål som en quest lägger i väskan utanför belöningslistan (Cozy Sleeping Bag). Andras rader och resten av meddelandet sparas aldrig; två inlämningar inom 4 s sparar inget. Från 1.0.34 sparas var du dog och var du kom tillbaka som ande (kyrkogården) som ett par med din fraktion – bara i den öppna världen, aldrig i en instans, och inget om vem eller vad som dödade dig. Samma ställe och kyrkogård sparas en gång. Paren visar var spelet faktiskt låter en återuppstå (guide.wow4ever.se/kartor/genvagar). Bossnamnet från `ENCOUNTER_END` jämförs bara, sparas aldrig. Mobs får bara ett ungefärligt område per 5 kart-% (din position när du tittade på dem, dagen utan klockslag) – inte en rutt. Från 1.0.35 får en mob som setts i en instans ett löpnummer (bara ordningen, ingen plats), så att den inte slängs först när listan med mobbar är full. Från 1.0.36 sparas var du går in i en instans: din position i det ögonblick laddningsskärmen börjar, en gång, och bara om du sedan hamnar i en instans eller raid (inte slagfält eller arena). Det är ingångens plats, aldrig en position inne i instansen – så hittar andra Forevers nya instanser.
- Mål och muspekare: bara varelser som ingen spelare styr. Spelare, husdjur, väktare, totem och sällskapsdjur hoppas alltid över (deras namn kan spelare välja), liksom allt där spelet inte svarar säkert (secret values). Inget om mobs läses i strid; kill-räkningen (1.0.5) läser bara om ditt mål har dött och om taggen är din.
- Installations-id:t är ett slumptal, skapat en gång. Det är inte kopplat till ditt Battle.net-konto.
- Addonen läser inga andra addons data och skickar ingenting själv. Det enda den gör är att skriva sin egen SavedVariables-fil.

Kontonamnet syns i sökvägen till filen (`WTF\Account\<KONTO>\`). Klienten skickar aldrig sökvägen, bara filens innehåll.

## Teknik och begränsningar

- **API:** Forever bygger på Mainline-klienten (spelvarianten "Camelot") och har Midnights regler för *secret values*. Varje värde från spelet kontrolleras med `issecretvalue()` innan det jämförs eller sparas, och varje API-anrop sker i `pcall` med funktionsdetektering.
- **Prestanda:** addonen använder ingen `OnUpdate`. Arbete görs bara när du interagerar med något, och omläsningar av försäljare och tränare väntar en kort stund (C_Timer) så att de inte körs för ofta. Samma position sparas inte igen inom en timme (0,5 kart-% tolerans), och listor som inte har ändrats ger ingen ny `seq`.
- **Tränartjänsternas spell-id** läses via `C_TooltipInfo.GetTrainerService`. Om det saknas används `GetTrainerServiceItemLink`.
- **Flåning och annan insamling** (från 1.0.3) känns igen på en lyckad Skinning/Mining/Herbalism-besvärjelse (alla id:n i Forevers spelfiler, och namnet som reserv) högst 3 sekunder före lootfönstret. Den gäller bara det lootfönstret. Fiske känns igen med `IsFishingLoot()`.
- **Questmål utan föremålsnamn** (t.ex. "0/8 ", eftersom namnet inte hunnit laddas) läses om vid `QUEST_LOG_UPDATE` och `ITEM_DATA_LOAD_RESULT`, högst en gång per sekund och högst 20 gånger. När namnet kommer uppdateras posten och får ny `seq`, så att den laddas upp igen. En läsbar text ersätts aldrig av en ofullständig.
- **Objektnamn** tas från målet för den senaste besvärjelse du kastade inom 15 sekunder före lootfönstret, men bara för Opening-, Mining- och Herb Gathering-besvärjelser (från 1.0.4, säkerhetsgranskningen L13) och aldrig om namnet är en spelares. Namnet används en gång och nollställs vid nästa besvärjelse. Saknas ett sådant namn sparas bara id:t.
- **Tjänste-NPC:er och brevlådor** (från 1.0.4): `MAIL_SHOW`, `AUCTION_HOUSE_SHOW`, `PET_STABLE_SHOW` och Mainlines `PLAYER_INTERACTION_MANAGER_FRAME_SHOW` (typerna slås upp med namn i `Enum.PlayerInteractionType`: `Auctioneer`, `StableMaster`, `SpiritHealer`, `MailInfo`). Händelser som klienten saknar registreras inte och gör ingenting.
- **Quests:** `minLvl` finns inte i Mainline-API:t och lämnas tomt. Nivån läses ur questloggen när du accepterar questen.
- **Vapen- och ridtränare** känns bara igen på den engelska undertiteln. Annars blir de `class`.
- **1.0.5:** fickstöld och förtrollningsupplösning känns igen som insamlingen (Pick Pocket 921 och Disenchant 13262 – de enda id:n med de namnen som spelare kastar i Forevers SpellName – och namnet som reserv). Kills läses vid `PLAYER_TARGET_CHANGED`, målets `UNIT_HEALTH` (bara för `target` där klienten har `RegisterUnitEvent`) och `PLAYER_REGEN_ENABLED`; `CanLootUnit` frågas en gång en sekund efter döden (C_Timer, ingen loop). Loot vars källa är en secret value kopplas till det döda målet om dess GUID är läsbar, annars till det senast vunna encountret (inom 5 minuter, en gång). Nya händelser som klienten saknar registreras inte och gör ingenting: `ENCOUNTER_END`, `CHAT_MSG_SYSTEM`, `CONFIRM_BINDER`, `BATTLEFIELDS_SHOW`, `CONFIRM_TALENT_WIPE`, `OPEN_TABARD_FRAME`, `ITEM_TEXT_BEGIN`, `PLAYER_SOFT_INTERACT_CHANGED`.

### Tärningsslag i grupp (1.0.11)
När någon annan öppnar en boss lik och föremålen delas ut genom tärningsslag (`START_LOOT_ROLL`) noteras de som bossens loot (`src = "boss"`, id = encounter-id) – inom `ENC_WINDOW` efter en vunnen `ENCOUNTER_END`. Taggen `h` byggs av encounter-id och serverns 5-minutersfönster (`GetServerTime`), samma för alla i gruppen och samma som bossens loot med dold källa, så servern räknar kampen en gång. Slag utan vunnen bosskamp (trash) hoppas över: vilket lik de kom från går inte att veta. Från 1.0.13 gäller fönstret bara tills gruppen går in i en ny strid (`PLAYER_REGEN_DISABLED` mer än 2 s efter kampen): Stockade 2026-11-12 visade att slag på trash som dödats efter bossen annars räknades till bossen. Med `/scout log on` syns överhoppade slag i chatten.
