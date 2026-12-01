using ForeverScout.Core;
using Xunit;

namespace ForeverScout.Tests;

/// <summary>
/// 1.0.22: annonsloggens vattenmärke med överlapp. Från Forever Marketplace 0.5.9 dateras en vidarebefordrad annons
/// efter när den SADES (upp till två timmar bakåt) och kan få en tid bakom vattenmärket. 1.0.21 skickade bara rader
/// nyare än vattenmärket och tappade dem tyst.
/// </summary>
public class Release122Tests
{
    private const long Now = 1_800_000_000;
    private static TradeActivityRow R(long t, int item = 5, long? price = null) => new(t, "S", item, null, price, null, null, null, null, null, null, null);

    [Fact]
    public void ARowDatedBehindTheWatermarkIsStillSentOnce()
    {
        // Första skickningen: två annonser, den senaste för tio minuter sedan.
        var file = new List<TradeActivityRow> { R(Now - 4000), R(Now - 600) };
        var first = TradeActivity.Select(file, null, Now);
        Assert.Equal(2, first.Count);
        long mark = first.Max(r => r.T);
        var sent = TradeActivity.SentAfter(null, first, mark);
        Assert.Equal(2, sent.Count);

        // Sedan kommer en vidarebefordrad annons som sades för 90 minuter sedan – bakom vattenmärket.
        var late = R(Now - 5400, 7);
        file.Add(late);
        var second = TradeActivity.Select(file, mark, Now, sent);
        Assert.Equal(new[] { late }, second);                       // bara den nya, inte de två som redan skickats
        sent = TradeActivity.SentAfter(sent, second, Math.Max(mark, second.Max(r => r.T)));
        Assert.Equal(3, sent.Count);

        // Samma fil igen: inget att skicka.
        Assert.Empty(TradeActivity.Select(file, mark, Now, sent));
    }

    [Fact]
    public void TheOverlapIsThreeHoursAndNoMore()
    {
        Assert.Equal(3 * 3600, TradeActivity.OverlapSeconds);
        long mark = Now - 100;
        var rows = new List<TradeActivityRow> { R(mark - 3 * 3600 - 1, 1), R(mark - 3 * 3600 + 1, 2), R(mark + 1, 3) };
        Assert.Equal(new[] { mark - 3 * 3600 + 1, mark + 1 }, TradeActivity.Select(rows, mark, Now, []).Select(r => r.T));
    }

    [Fact]
    public void AnUpgradeFromTheOldClientResendsTheOverlapOnceAndThenRemembersIt()
    {
        // 1.0.21 lämnade ett vattenmärke men inga märken: raderna i överlappet skickas en gång till (servern lagrar
        // inte samma rad två gånger), sedan aldrig mer.
        var file = new List<TradeActivityRow> { R(Now - 9 * 3600, 1), R(Now - 3600, 2), R(Now - 60, 3) };
        long mark = Now - 60;
        var resend = TradeActivity.Select(file, mark, Now, null);
        Assert.Equal(new[] { Now - 3600, Now - 60 }, resend.Select(r => r.T));
        var sent = TradeActivity.SentAfter(null, resend, mark);
        Assert.Empty(TradeActivity.Select(file, mark, Now, sent));
    }

    [Fact]
    public void SentKeysTellRowsApartAndOldOnesAreDropped()
    {
        Assert.NotEqual(TradeActivity.SentKey(R(Now, 5, 100)), TradeActivity.SentKey(R(Now, 5, 200)));
        Assert.Equal(TradeActivity.SentKey(R(Now, 5, 100)), TradeActivity.SentKey(R(Now, 5, 100)));
        Assert.Matches("^" + Now + ":[0-9A-F]{16}$", TradeActivity.SentKey(R(Now)));
        // Märken äldre än överlappet bakom det nya vattenmärket behövs inte och sparas inte; trasiga märken kastas.
        var kept = TradeActivity.SentAfter([TradeActivity.SentKey(R(Now - 4 * 3600)), TradeActivity.SentKey(R(Now - 3600)), "skräp"], [R(Now)], Now);
        Assert.Equal(2, kept.Count);
        Assert.DoesNotContain("skräp", kept);
    }
}
