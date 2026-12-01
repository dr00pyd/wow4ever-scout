using System.IO.Compression;

namespace ForeverScout.Core;

/// <summary>
/// Installerar/uppdaterar addonen i &lt;spel&gt;\Interface\AddOns\ForeverScout. 1.0.20: samma kod installerar också den
/// fristående addonen Forever Marketplace (<see cref="MarketplaceName"/>, se <see cref="MarketplaceInstaller"/>) – med
/// samma skydd: bara tillåtna filtyper, bara filer under addonens egen mapp i zip:en, byte via .new/.old och
/// återställning om bytet misslyckas. Bara de två fasta mappnamnen går att installera (SafeFs tillåter inga andra).
/// </summary>
public static class AddonInstaller
{
    public const string AddonName = "ForeverScout";
    /// <summary>1.0.20: mappen för Forever Marketplace under Interface\AddOns.</summary>
    public const string MarketplaceName = "ForeverMarketplace";

    /// <summary>Filtyper som får finnas i addonen. Inget körbart.</summary>
    private static readonly HashSet<string> AllowedExt = new(StringComparer.OrdinalIgnoreCase)
        { ".lua", ".toc", ".xml", ".md", ".txt", ".tga", ".blp" };

    public sealed record AddonFile(string RelativePath, byte[] Data);

    /// <summary>Bara våra två addonmappar – allt annat är ett programfel.</summary>
    private static string Known(string name) =>
        name is AddonName or MarketplaceName ? name : throw new ArgumentException("unknown addon folder", nameof(name));

    public static string TargetDir(GameDir dir, string name = AddonName) => Path.Combine(dir.AddOnsDir, Known(name));

    /// <summary>"## Version: 1.0.0" ur .toc-filen.</summary>
    public static string? TocVersion(string tocText)
    {
        foreach (var line in tocText.Split('\n'))
        {
            var l = line.Trim();
            if (l.StartsWith("## Version:", StringComparison.OrdinalIgnoreCase)) return l[11..].Trim();
        }
        return null;
    }

    public static string? InstalledVersion(GameDir dir, string name = AddonName)
    {
        try
        {
            var target = TargetDir(dir, name);
            var toc = SafeFs.DirectoryExists(target) ? SafeFs.GetFiles(target, "*.toc").OrderBy(f => f.Length).FirstOrDefault() : null;
            return toc is null ? null : TocVersion(SafeFs.ReadAllText(toc));
        }
        catch (Exception ex) when (ex is SafeFsException or IOException or UnauthorizedAccessException) { return null; }
    }

    public static string? BundledVersion(IReadOnlyList<AddonFile> files)
    {
        var toc = files.FirstOrDefault(f => f.RelativePath.EndsWith(".toc", StringComparison.OrdinalIgnoreCase) && !f.RelativePath.Contains('/'));
        return toc is null ? null : TocVersion(System.Text.Encoding.UTF8.GetString(toc.Data));
    }

    /// <summary>Jämför versioner "1.2.3" (saknad/ogiltig räknas som äldst).</summary>
    public static int CompareVersions(string? a, string? b)
    {
        static Version P(string? s) => Version.TryParse((s ?? "").Split('-', '+')[0], out var v) ? v : new Version(0, 0);
        return P(a).CompareTo(P(b));
    }

    /// <summary>Vad ska göras med addonen efter en versionskontroll? Se <see cref="Decide"/>.</summary>
    public enum UpdateAction
    {
        /// <summary>Inget att göra.</summary>
        None,
        /// <summary>Hämta och installera den signerade addonen (ingen addon finns, eller den signerade är nyare).</summary>
        Install,
        /// <summary>Den installerade versionen är spärrad och ingen nyare signerad finns: ladda inte upp, tala om det.</summary>
        BlockedWaiting,
    }

    /// <summary>
    /// L10: installera bara den signerade addonen om ingen addon finns eller om den är NYARE än den installerade.
    /// Spärrlistan (<c>blockedAddons</c>) och serverns <c>422 addon-blocked</c> (<paramref name="alsoBlocked"/>) är inte
    /// signerade – de får bara stoppa uppladdningen och visa ett meddelande, aldrig leda till en äldre addon. En
    /// nedgradering skulle kräva ett signerat fält, och något sådant finns inte i versionsinfon (1.0.7).
    /// </summary>
    public static UpdateAction Decide(string? installed, SignedRelease release, IEnumerable<string>? alsoBlocked = null)
    {
        bool releaseUsable = release.AddonFile is not null && !release.IsAddonBlocked(release.Addon);
        if (releaseUsable && (installed is null || CompareVersions(release.Addon, installed) > 0)) return UpdateAction.Install;
        bool installedBlocked = installed is not null
            && (release.IsAddonBlocked(installed) || (alsoBlocked?.Contains(installed, StringComparer.Ordinal) ?? false));
        return installedBlocked ? UpdateAction.BlockedWaiting : UpdateAction.None;
    }

    /// <summary>Behöver addonen installeras eller uppdateras?</summary>
    public static bool NeedsInstall(GameDir dir, IReadOnlyList<AddonFile> files) =>
        files.Count > 0 && (InstalledVersion(dir) is not { } inst || CompareVersions(BundledVersion(files), inst) > 0);

    /// <summary>Skriver filerna till en temporär katalog bredvid och byter sedan ut den gamla (atomärt så långt det går).</summary>
    /// <param name="name">1.0.20: addonmappen – <see cref="AddonName"/> eller <see cref="MarketplaceName"/>.</param>
    public static void Install(GameDir dir, IReadOnlyList<AddonFile> files, string name = AddonName)
    {
        if (files.Count == 0) throw new ScoutException(ErrorCodes.AddonMissing);
        SafeFs.CreateDirectory(dir.AddOnsDir);
        var target = TargetDir(dir, name);
        var staging = target + ".new";
        var old = target + ".old";
        SafeFs.DeleteDirectory(staging);
        SafeFs.CreateDirectory(staging);
        var stagingFull = Path.GetFullPath(staging) + Path.DirectorySeparatorChar;
        bool scout = name == AddonName;
        // 1.0.18: kvittot i spelet (Receipt.lua) skrivs av klienten efter varje uppladdning. Den nya addonen kommer med
        // en tom standardfil – ett befintligt kvitto behålls, annars skulle addonen efter en uppdatering säga att inget
        // har skickats. Kvittot läses strikt (bara klientens eget format) och skrivs om från talen, aldrig kopierat.
        // 1.0.20: bara i ForeverScout – Forever Marketplace har inga filer som klienten skriver.
        var receipt = scout ? AddonReceipt.ReadInstalled(dir) : null;
        // 1.0.19: en daglig bildlista som klienten skrivit och som är nyare än den som följer med addonen behålls (läst
        // strikt, skriven om från talen – samma princip som kvittot).
        var ownList = scout ? ShotListFile.ReadInstalledOwn(dir) : null;
        foreach (var f in files)
        {
            var rel = f.RelativePath.Replace('/', Path.DirectorySeparatorChar);
            if (!AllowedExt.Contains(Path.GetExtension(rel))) continue;
            var dest = Path.GetFullPath(Path.Combine(staging, rel));
            if (!dest.StartsWith(stagingFull, StringComparison.OrdinalIgnoreCase)) continue; // ingen ../
            SafeFs.CreateDirectory(Path.GetDirectoryName(dest)!);
            bool isReceipt = receipt is not null && string.Equals(f.RelativePath, AddonReceipt.FileName, StringComparison.OrdinalIgnoreCase);
            bool keepList = ownList is not null && string.Equals(f.RelativePath, ShotListFile.FileName, StringComparison.OrdinalIgnoreCase)
                && string.CompareOrdinal(ownList.Built, ShotListFile.BuiltOf(System.Text.Encoding.UTF8.GetString(f.Data)) ?? "") > 0;
            SafeFs.WriteAllBytes(dest, isReceipt ? System.Text.Encoding.ASCII.GetBytes(AddonReceipt.Render(receipt!))
                : keepList ? System.Text.Encoding.ASCII.GetBytes(ShotListFile.Render(ownList!)) : f.Data);
        }
        SafeFs.DeleteDirectory(old);
        bool hadOld = SafeFs.DirectoryExists(target);
        if (hadOld) SafeFs.MoveDirectory(target, old);
        try
        {
            SafeFs.MoveDirectory(staging, target);
            // Den nya addonen ska gå att läsa (rätt .toc) innan den gamla tas bort.
            if (BundledVersion(files) is { } want && CompareVersions(InstalledVersion(dir, name), want) != 0) throw new ScoutException(ErrorCodes.AddonInvalid);
        }
        catch (Exception ex) when (hadOld && ex is IOException or UnauthorizedAccessException or ScoutException)
        {
            // 1.0.19: bytet misslyckades halvvägs (spelet eller en virusskanner höll en fil, disken full) – förr kunde
            // spelaren stå helt utan addon. Nu läggs den gamla tillbaka och felet visas; nästa kontroll försöker igen.
            Rollback(target, old, staging, scout ? "addon" : "marketplace");
            throw;
        }
        try { SafeFs.DeleteDirectory(old); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>Lägger tillbaka den gamla addonen efter ett misslyckat byte (bästa försök).</summary>
    private static void Rollback(string target, string old, string staging, string logKind)
    {
        try
        {
            if (!SafeFs.DirectoryExists(old)) return;
            if (SafeFs.DirectoryExists(target))
            {
                SafeFs.DeleteDirectory(staging);
                SafeFs.MoveDirectory(target, staging); // den halvfärdiga nya – städas vid nästa installation
            }
            SafeFs.MoveDirectory(old, target);
            UploadLog.Append(logKind, 0, "", "rollback ok");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ScoutException)
        {
            UploadLog.Append(logKind, 0, "", "rollback failed " + ex.GetType().Name);
        }
    }

    /// <summary>Läser en addon-zip (från servern, redan sha256-kontrollerad). Mappen "ForeverScout/" i zip:en tas bort ur sökvägen.</summary>
    /// <param name="name">1.0.20: addonmappen. För <see cref="MarketplaceName"/> tas BARA filer under
    /// "ForeverMarketplace/" med – allt annat i zip:en (andra mappar, filer i roten) hoppas över.</param>
    public static List<AddonFile> FromZip(byte[] zip, string name = AddonName)
    {
        try { return ReadZip(zip, Known(name)); }
        catch (InvalidDataException ex) { throw new ScoutException(ErrorCodes.AddonInvalid, inner: ex); }
    }

    private static List<AddonFile> ReadZip(byte[] zip, string name)
    {
        var list = new List<AddonFile>();
        using var za = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        long total = 0;
        foreach (var e in za.Entries)
        {
            if (string.IsNullOrEmpty(e.Name)) continue;
            var rel = e.FullName.Replace('\\', '/');
            if (rel.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase)) rel = rel[(name.Length + 1)..];
            else if (name != AddonName) continue; // 1.0.20: bara addonens egen mapp
            if (rel.Contains("..") || rel.StartsWith('/')) continue;
            if (!AllowedExt.Contains(Path.GetExtension(rel))) continue;
            total += e.Length;
            if (total > 20 * 1024 * 1024) throw new ScoutException(ErrorCodes.AddonTooLarge);
            using var s = e.Open();
            using var ms = new MemoryStream();
            s.CopyTo(ms);
            list.Add(new AddonFile(rel, ms.ToArray()));
        }
        if (BundledVersion(list) is null) throw new ScoutException(ErrorCodes.AddonInvalid);
        return list;
    }
}
