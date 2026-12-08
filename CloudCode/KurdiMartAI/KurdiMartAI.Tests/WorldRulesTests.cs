using KurdiMartAI;
using Newtonsoft.Json.Linq;

namespace KurdiMartAI.Tests;

public class WorldRulesTests
{
    const long Now = 1_800_000_000;

    static PlotRecord Record(string owner, long seen) => new() { Owner = owner, Store = "Shop", Invite = "ABC234", Seen = seen };

    [Test]
    public void FirstFreePlotSkipsTakenPlots()
    {
        var taken = new Dictionary<int, PlotRecord> { [1] = Record("a", Now), [2] = Record("b", Now), [4] = Record("c", Now) };
        Assert.That(WorldRules.FirstFreePlot(taken), Is.EqualTo(3));
    }

    [Test]
    public void FullWorldHasNoFreePlot()
    {
        var taken = Enumerable.Range(1, WorldRules.PlotsPerWorld).ToDictionary(p => p, p => Record("p" + p, Now));
        Assert.That(WorldRules.FirstFreePlot(taken), Is.EqualTo(0));
    }

    [Test]
    public void StoresExpireAfterSevenDaysOffline()
    {
        Assert.That(WorldRules.IsExpired(Record("a", Now - 6 * 86400), Now), Is.False);
        Assert.That(WorldRules.IsExpired(Record("a", Now - 7 * 86400 - 1), Now), Is.True);
        Assert.That(WorldRules.IsOnline(Record("a", Now - 60), Now), Is.True);
        Assert.That(WorldRules.IsOnline(Record("a", Now - 600), Now), Is.False);
    }

    [Test]
    public void InviteCodesAreSixReadableCharactersAndUnique()
    {
        var random = new Random(4);
        var used = new HashSet<string>();
        for (var i = 0; i < 200; i++)
        {
            var code = WorldRules.NewInviteCode(random, used);
            Assert.That(code, Has.Length.EqualTo(6));
            Assert.That(code, Does.Match("^[A-HJ-NP-Z2-9]{6}$"));
            Assert.That(used.Add(code), Is.True);
        }
    }

    [Test]
    public void ParsesStoredValuesInEveryShape()
    {
        var json = WorldRules.Serialize(Record("player1", Now));
        Assert.That(WorldRules.Parse(json)!.Owner, Is.EqualTo("player1"));
        Assert.That(WorldRules.Parse(new JValue(json))!.Invite, Is.EqualTo("ABC234"));
        Assert.That(WorldRules.Parse(JObject.Parse(json))!.Store, Is.EqualTo("Shop"));
        Assert.That(WorldRules.Parse("\"" + json.Replace("\"", "\\\"") + "\"")!.Owner, Is.EqualTo("player1"));
        Assert.That(WorldRules.Parse("not json"), Is.Null);
        Assert.That(WorldRules.Parse(null), Is.Null);
    }

    [Test]
    public void OnlyTheOwnerSeesTheInviteCode()
    {
        var record = Record("owner", Now);
        Assert.That(WorldRules.ToInfo(3, record, "owner", Now).Invite, Is.EqualTo("ABC234"));
        Assert.That(WorldRules.ToInfo(3, record, "visitor", Now).Invite, Is.Empty);
    }

    [Test]
    public void CleansNames()
    {
        Assert.That(WorldRules.Clean("  <b>Hama\u0007 Market</b>  ", 24, "x"), Is.EqualTo("bHama Market/b"));
        Assert.That(WorldRules.Clean("   ", 24, "KurdiMart"), Is.EqualTo("KurdiMart"));
        Assert.That(WorldRules.Clean(new string('a', 40), 24, "x"), Has.Length.EqualTo(24));
    }
}
