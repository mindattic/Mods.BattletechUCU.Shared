using System.Linq;
using Mods.BattletechUCU.Coop;
using Mods.BattletechUCU.Shared;
using NUnit.Framework;

/// <summary>Forming the party, arranging its seats, and seats owning Mechs (1:M) or spectating, on the ship and in battle.</summary>
[NonParallelizable]
public class PartyTests
{
    [SetUp] public void Spectate() => LanceSplit.UseDefaults(true);
    [TearDown] public void Classic() => LanceSplit.UseDefaults(false);

    // ---- seats: the host arranges them

    [Test]
    public void MovingIntoAnOpenSeatLeavesTheOldOneOpen()
    {
        var book = new CoopRules.SeatBook();
        book.Seat(new[] { "a", "b" });
        Assert.That(book.Move("a", 4, new[] { "a", "b" }), Is.True);
        Assert.That(book.Seat(new[] { "a", "b" }), Is.EqualTo(new[] { "", null, "b", "a" }));
    }

    [Test]
    public void MovingIntoATakenSeatSwapsThePlayers()
    {
        var book = new CoopRules.SeatBook();
        book.Seat(new[] { "a", "b", "c" });
        Assert.That(book.Move("c", 2, new[] { "a", "b", "c" }), Is.True);
        Assert.That(book.SeatOf("c"), Is.EqualTo(2));
        Assert.That(book.SeatOf("a"), Is.EqualTo(4));
        Assert.That(book.Seat(new[] { "a", "b", "c" }), Is.EqualTo(new[] { "", "c", "b", "a" }));
    }

    [Test]
    public void TakingTheSeatOfSomeoneAwayForgetsThem_TheyGetAFreeSeatOnReturn()
    {
        var book = new CoopRules.SeatBook();
        book.Seat(new[] { "a", "b" });
        Assert.That(book.Move("a", 3, new[] { "a" }), Is.True); // b is away
        Assert.That(book.SeatOf("b"), Is.EqualTo(0));
        Assert.That(book.Seat(new[] { "a", "b" }), Is.EqualTo(new[] { "", "b", "a", null }));
    }

    [TestCase(1, TestName = "the host's seat")]
    [TestCase(5, TestName = "no fifth seat")]
    [TestCase(2, TestName = "already there")]
    public void RefusedMoves(int seat)
    {
        var book = new CoopRules.SeatBook();
        book.Seat(new[] { "a" });
        Assert.That(book.Move("a", seat, new[] { "a" }), Is.False);
        Assert.That(book.SeatOf("a"), Is.EqualTo(2));
    }

    [Test]
    public void AMovedPlayerTakesTheSeatsMechs()
    {
        var book = new CoopRules.SeatBook();
        book.Seat(new[] { "a", "b" });
        LanceSplit.SetPlanned(2, SlotOwner.Player3);
        LanceSplit.SetPlanned(3, SlotOwner.Player3);
        book.Move("a", 3, new[] { "a", "b" });
        string[] seats = book.Seat(new[] { "a", "b" });
        var owners = new System.Collections.Generic.List<string> { "", "", "", "" };
        CoopRules.ApplySplit(owners, 4, seats);
        Assert.That(owners, Is.EqualTo(new[] { "", "", "a", "a" }));
    }

    // ---- seats own Mechs: any number, or none

    [Test]
    public void ASeatCanHoldManyMechsOrNone()
    {
        LanceSplit.SetPlanned(0, SlotOwner.Guest);
        LanceSplit.SetPlanned(1, SlotOwner.Guest);
        LanceSplit.SetPlanned(3, SlotOwner.Guest);
        Assert.That(CoopRules.SeatHoldsText(2), Is.EqualTo("Mechs 1, 2, 4"));
        Assert.That(CoopRules.SeatHoldsText(1), Is.EqualTo("Mech 3"));
        Assert.That(CoopRules.SeatHoldsText(3), Is.EqualTo("Spectator"));
    }

    [Test]
    public void ShareEvenlyDealsTheMechsInTurn()
    {
        Assert.That(CoopRules.PlanLetters(CoopRules.SharedPlan(new[] { 1, 2 })).Substring(0, 4), Is.EqualTo("HGHG"));
        Assert.That(CoopRules.PlanLetters(CoopRules.SharedPlan(new[] { 4, 2, 1, 3 })).Substring(0, 4), Is.EqualTo("HG34"));
        Assert.That(CoopRules.PlanLetters(CoopRules.SharedPlan(new[] { 3 })).Substring(0, 4), Is.EqualTo("H3H3"), "the host is always dealt in");
        Assert.That(CoopRules.PlanLetters(CoopRules.SharedPlan(new[] { 1 })).Substring(0, 4), Is.EqualTo("HHHH"));
    }

    // ---- in battle: the plan decides, between turns

    [Test]
    public void InBattleAMechGoesToTheSeatsPlayerWhenTheyAreHere() =>
        Assert.That(CoopRules.BattleOwnerFor("b", true, "host", "host", false), Is.EqualTo("b"));

    [Test]
    public void InBattleAnEmptySeatsMechIsTheHosts() =>
        Assert.That(CoopRules.BattleOwnerFor(null, false, "host", "b", true), Is.EqualTo("host"));

    [Test]
    public void InBattleAMechOfSomeoneWhoDroppedIsLeftForTheRejoinWait() =>
        Assert.That(CoopRules.BattleOwnerFor(null, false, "host", "b", false), Is.Null);

    [Test]
    public void InBattleNothingChangesWhenItAlreadyMatches() =>
        Assert.That(CoopRules.BattleOwnerFor("b", true, "host", "b", true), Is.Null);

    // ---- the next step, for the host and for guests

    [Test]
    public void TheHostIsWalkedThroughFormingTheParty()
    {
        Assert.That(CoopRules.NextStep(false, true, false, 1, 0, 1, null).title, Is.EqualTo("OPEN YOUR PARTY"));
        Assert.That(CoopRules.NextStep(false, false, true, 1, 0, 1, "Mechs 1-4").title, Is.EqualTo("INVITE YOUR FRIENDS"));
        Assert.That(CoopRules.NextStep(false, false, true, 3, 0, 1, "Mechs 1-4").title, Is.EqualTo("GIVE THEM MECHS"));
        Assert.That(CoopRules.NextStep(false, false, true, 3, 2, 1, "Mechs 1-2").title, Is.EqualTo("PARTY READY"));
        Assert.That(CoopRules.NextStep(false, true, true, 3, 2, 1, null).title, Is.EqualTo("YOUR PARTY IS WAITING"));
    }

    [Test]
    public void AGuestIsToldHowToJoinTheirSeatAndWhatTheyCommand()
    {
        Assert.That(CoopRules.NextStep(true, true, false, 1, 0, 0, null).text, Does.Contain("Invite to Game"));
        Assert.That(CoopRules.NextStep(true, true, true, 2, 0, 2, null).title, Is.EqualTo("WAITING FOR THE HOST"));
        var spectating = CoopRules.NextStep(true, false, true, 2, 0, 3, null);
        Assert.That(spectating.title, Is.EqualTo("YOU ARE PLAYER 3"));
        Assert.That(spectating.text, Does.Contain("spectating"));
        Assert.That(CoopRules.NextStep(true, false, true, 2, 1, 2, "Mechs 3, 4").text, Does.Contain("You command Mechs 3, 4"));
        Assert.That(CoopRules.NextStep(true, false, true, 4, 3, 0, null).title, Is.EqualTo("YOU'RE WATCHING"));
    }

    [Test]
    public void HowToPlayExplainsSeatsJoiningAndChangingAnyTime()
    {
        string all = string.Join("\n", CoopRules.HowToPlay(false).Select(s => s.title + " " + s.text));
        foreach (string topic in new[] { "SEATS", "JOINING A FRIEND", "CHANGE IT ANY TIME", "any number of Mechs, or none", "main menu" })
            Assert.That(all, Does.Contain(topic));
        Assert.That(all, Does.Not.Contain("Skirmish").IgnoreCase);
    }
}

public class IntroTextTests
{
    [Test]
    public void OneMessageNamesTheVersionSteamInviteAndCoop()
    {
        string text = CoopRules.IntroText("CampaignCoop", "2.4.4-5B");
        Assert.That(text, Does.StartWith("CampaignCoop v2.4.4-5B uses Steam Invite"));
        Assert.That(text, Does.Contain("select COOP from the main menu"));
    }
}

public class ModRulesTests
{
    [TestCase(false, "CAMPAIGN COOP v2.4.4-5B", "Campaign Coop: ")]
    [TestCase(true, "CAREER COOP v2.4.4-5B", "Career Coop: ")]
    public void EachModeExplainsItsOwnRules(bool career, string title, string prefix)
    {
        var rules = CoopRules.ModRules(career, "2.4.4-5B");
        Assert.That(rules.title, Is.EqualTo(title));
        Assert.That(rules.text, Does.Contain("Invite to Game"));
        Assert.That(rules.text, Does.Contain("COOP > MECHS"));
        Assert.That(rules.text, Does.Contain(prefix));
        Assert.That(rules.text, Does.Contain("pauses and hides"), "a mode without its co-op mod pauses co-op, never breaks it");
        Assert.That(rules.text, Does.Contain("whoever sits there next"), "a seat keeps its Mechs and MechWarriors for the next occupant");
        Assert.That(rules.text, Does.Not.Contain("'Mech"));
    }

    [Test]
    public void TheRulesNameNoKeys()
    {
        foreach (bool career in new[] { false, true })
            Assert.That(CoopRules.ModRules(career, "1").text, Does.Not.Match(@"\b(F\d+|PageUp|PageDown|Ctrl|Shift|press)\b"));
    }
}

public class OldSavePlanTests
{
    [Test]
    public void ASeamlessCoopSavesPlanStillLoads()
    {
        string tag = CoopRules.PlanTag(new[] { SlotOwner.Guest, SlotOwner.Player3, SlotOwner.Host, SlotOwner.Player4 });
        Assert.That(tag, Does.StartWith(CoopRules.PlanTagPrefix));
        string old = CoopRules.OldPlanTagPrefix + tag.Substring(CoopRules.PlanTagPrefix.Length);
        Assert.That(CoopRules.ReadPlanTag(new[] { "other", old }), Is.EqualTo(CoopRules.ReadPlanTag(new[] { tag })));
        Assert.That(CoopRules.IsPlanTag(old) && CoopRules.IsPlanTag(tag) && !CoopRules.IsPlanTag("x"), Is.True);
    }
}

public class SkipIntroWordsTests
{
    [Test]
    public void OffWordsAreUcusOwn()
    {
        Assert.That(new[] { "0", "false", "OFF" }.All(CoopRules.IsOffWord), Is.True);
        Assert.That(new[] { "1", "true", "on", "" }.Any(CoopRules.IsOffWord), Is.False);
    }
}
