using System;
using System.Linq;
using FrcRl.Online;
using NUnit.Framework;

namespace FrcRl.Tests
{
    /// <summary>Joining, choosing robots and leaving, over a pretend network. No field needed.</summary>
    public class LobbyTests
    {
        float now;
        PracticeLink wire;
        Session host;

        [SetUp]
        public void Open()
        {
            now = 0f;
            wire = new PracticeLink(new PracticeLink.Conditions { delay = 0.05f, clock = () => now });
            host = new Session(wire, true, "Host", "1.0", () => now);
        }

        Session Join(string name, string version = "1.0") => new Session(wire.Join(), false, name, version);

        void Pass(params Session[] others)
        {
            for (int i = 0; i < 20; i++)
            {
                now += 0.05f;
                host.Poll();
                foreach (Session s in others) s.Poll();
            }
        }

        static string Seats(Session s) => string.Join(" ", s.Players.OrderBy(p => p.spot).Select(p => $"{p.name}:{p.spot}"));

        [Test]
        public void EveryoneSeesTheSameLobby()
        {
            Session a = Join("Ann"), b = Join("Bo");
            Assert.That(a.Stage, Is.EqualTo(Stage.Connecting));
            Pass(a, b);
            Assert.That(a.Stage, Is.EqualTo(Stage.Lobby));
            Assert.That(Seats(host), Is.EqualTo("Host:0 Bo:1 Ann:3").Or.EqualTo("Host:0 Ann:3 Bo:4"), "people are spread over both alliances");
            Assert.That(Seats(a), Is.EqualTo(Seats(host)));
            Assert.That(Seats(b), Is.EqualTo(Seats(host)));
            Assert.That(a.Mine.name, Is.EqualTo("Ann"));

            a.WantSpot(0); // taken
            Pass(a, b);
            Assert.That(a.Mine.spot, Is.EqualTo(3));
            a.WantSpot(5);
            Pass(a, b);
            Assert.That(b.Players.Single(p => p.name == "Ann").spot, Is.EqualTo(5));
            Assert.That(a.NextSpot(5, 1), Is.Not.EqualTo(0), "spots that are taken are skipped");

            host.Change(new Setup { blueLevel = 2, redLevel = 1, redDefends = true });
            Pass(a, b);
            Assert.That((a.Setup.blueLevel, a.Setup.redLevel, a.Setup.blueDefends, a.Setup.redDefends), Is.EqualTo((2, 1, false, true)));
        }

        [Test]
        public void OneOnOneHasRoomForTwo()
        {
            Session a = Join("Ann"), b = Join("Bo");
            Pass(a, b);
            host.Change(new Setup { blueRobots = 1, redRobots = 1 });
            Pass(a, b);
            Assert.That(Seats(a), Is.EqualTo("Bo:-1 Host:0 Ann:3"));
            Assert.That(host.Waiting, Is.Not.Null);
            host.StartMatch();
            Assert.That(host.Playing, Is.False);
            host.Change(new Setup());
            Pass(a, b);
            Assert.That(host.Waiting, Is.Null);
            Assert.That(b.Mine.spot, Is.GreaterThanOrEqualTo(0));
        }

        [Test]
        public void AlliancesCanHaveDifferentSizes()
        {
            Session a = Join("Ann"), b = Join("Bo");
            Pass(a);
            Pass(a, b);
            Assert.That(Seats(host), Is.EqualTo("Host:0 Ann:3 Bo:4"));
            host.WantSpot(2);
            host.Change(new Setup { blueRobots = 2, redRobots = 1 });
            Pass(a, b);
            Assert.That(Seats(b), Is.EqualTo("Host:0 Bo:1 Ann:3"), "whoever does not fit changes sides, and nobody else does");
            Assert.That(b.Setup.Size, Is.EqualTo("2v1"));
            Assert.That(Enumerable.Range(0, 6).Where(b.IsOpen), Is.EqualTo(new[] { 0, 1, 3 }));
            Assert.That(host.Waiting, Is.Null);
            a.WantSpot(4); // not in this match
            Pass(a, b);
            Assert.That(a.Mine.spot, Is.EqualTo(3));

            Session c = Join("Cy");
            Pass(a, b, c);
            Assert.That(c.Mine.spot, Is.EqualTo(-1));
            Assert.That(host.Waiting, Does.Contain("2v1").And.Contain("3 players"));
            host.StartMatch();
            Assert.That(host.Playing, Is.False);
            b.Leave();
            Pass(a, c);
            Assert.That(c.Mine.spot, Is.EqualTo(1), "a robot that comes free goes to whoever is waiting");
            host.StartMatch();
            Pass(a, c);
            Assert.That(a.Stage, Is.EqualTo(Stage.Match));
            Assert.That(a.DriverOf(1).name, Is.EqualTo("Cy"));
        }

        [Test]
        public void EverySizeSeatsAsManyPeopleAsFit([Values(1, 2, 3)] int blue, [Values(1, 2, 3)] int red)
        {
            Session[] five = Enumerable.Range(1, 5).Select(i => Join("P" + i)).ToArray();
            Pass(five);
            host.Change(new Setup { blueRobots = blue, redRobots = red });
            Pass(five);
            Assert.That(host.Mine.spot, Is.Not.Negative, "the host always plays");
            Assert.That(five[4].Players.Where(p => p.spot >= 0).Select(p => p.spot).OrderBy(s => s), Is.EqualTo(Enumerable.Range(0, 6).Where(host.IsOpen)));
            Assert.That(host.Waiting == null, Is.EqualTo(blue + red == 6));
            host.Change(new Setup());
            Assert.That(host.Players.Select(p => p.spot).Distinct().Count(s => s >= 0), Is.EqualTo(6));
        }

        [Test]
        public void NamesAreCleanAndDifferent()
        {
            Session a = Join("  <b>Host</b>\n"), b = Join("host"), c = Join(""), d = Join("A very long name indeed");
            Pass(a, b, c, d);
            Assert.That(host.Players.Select(p => p.name), Is.EqualTo(new[] { "Host", "bHost/b", "host 2", "Player", "A very long na" }));
        }

        [Test]
        public void OtherVersionsAndSeventhPlayersAreToldWhy()
        {
            Session old = Join("Old", "0.9");
            Pass(old);
            Assert.That(old.Stage, Is.EqualTo(Stage.Closed));
            Assert.That(old.Ending, Does.Contain("version"));
            Session[] five = Enumerable.Range(1, 5).Select(i => Join("P" + i)).ToArray();
            Pass(five);
            Assert.That(five.All(s => s.Stage == Stage.Lobby));
            Session extra = Join("Extra");
            Pass(five.Append(extra).ToArray());
            Assert.That(extra.Ending, Does.Contain("full"));
            Assert.That(host.Players, Has.Count.EqualTo(6));
        }

        [Test]
        public void DropOutsGetTheirRobotBack()
        {
            Session a = Join("Ann");
            Pass(a);
            int gone = -1;
            bool started = false;
            host.PlayerLeft += spot => gone = spot;
            a.MatchStarting += () => started = true;
            host.StartMatch();
            Pass(a);
            Assert.That(started, Is.True);
            Assert.That(host.EveryoneLoaded, Is.False);
            a.ReportLoaded();
            Pass(a);
            Assert.That(host.EveryoneLoaded, Is.True);
            Assert.That(a.DriverOf(3).name, Is.EqualTo("Ann"));

            a.Leave();
            Pass(a);
            Assert.That(gone, Is.EqualTo(3));
            Assert.That(host.DriverOf(3), Is.Null);
            Assert.That(host.Players, Has.Count.EqualTo(1));

            // Somebody new has to wait for the next match. Ann does not.
            Session b = Join("Bo"), again = Join("Ann");
            bool late = false, back = false;
            b.MatchStarting += () => late = true;
            again.MatchStarting += () => back = true;
            Pass(b, again);
            Assert.That(late, Is.False);
            Assert.That(b.Stage, Is.EqualTo(Stage.Lobby));
            Assert.That(b.Playing, Is.True);
            Assert.That(back, Is.True);
            Assert.That(b.DriverOf(3).name, Is.EqualTo("Ann"));

            bool lobby = false;
            again.BackToLobby += () => lobby = true;
            host.ReturnToLobby();
            Pass(b, again);
            Assert.That(lobby, Is.True);
            Assert.That(b.Playing, Is.False);
            host.StartMatch();
            Pass(b, again);
            Assert.That(late, Is.True, "Bo plays in the next one");
        }

        [Test]
        public void ACrashedPlayerGetsBackInBeforeTheOldConnectionEnds()
        {
            Session a = Join("Ann");
            Pass(a);
            host.StartMatch();
            a.MatchStarting += a.ReportLoaded;
            Pass(a);
            Assert.That(host.EveryoneLoaded, Is.True);
            Session twin = Join("Ann"); // while she is still playing, this has to be somebody else
            Pass(a, twin);
            Assert.That(twin.Mine.name, Is.EqualTo("Ann 2"));
            Assert.That(twin.Stage, Is.EqualTo(Stage.Lobby));
            twin.Leave();
            for (int i = 0; i < 4; i++) Pass(); // nothing from Ann for a while, and no goodbye either
            Session again = Join("Ann");
            Pass(again);
            Assert.That(again.Stage, Is.EqualTo(Stage.Match));
            Assert.That(again.Mine.name, Is.EqualTo("Ann"));
            Assert.That(host.DriverOf(3).id, Is.EqualTo(again.Me));
            Assert.That(host.Players, Has.Count.EqualTo(2));
        }

        [Test]
        public void EveryoneHearsThatTheHostLeft()
        {
            Session a = Join("Ann");
            Pass(a);
            bool closed = false;
            a.Closed += () => closed = true;
            host.Leave();
            Pass(a);
            Assert.That(closed, Is.True);
            Assert.That(a.Ending, Does.Contain("host"));
        }

        [Test]
        public void NonsenseIsIgnored()
        {
            Session a = Join("Ann");
            Pass(a);
            host.StartMatch();
            Pass(a);
            var random = new Random(3);
            PracticeLink stranger = wire.Join();
            var p = new Packet();
            for (int i = 0; i < 3000; i++)
            {
                p.Start((Kind)random.Next(0, 16));
                for (int n = random.Next(0, 60); n > 0; n--) p.Byte(random.Next(256));
                stranger.Send(0, p, true);
                if (i % 100 == 0) Pass(a);
            }
            Pass(a);
            Assert.That(host.Players, Has.Count.EqualTo(2));
            Assert.That(a.Stage, Is.EqualTo(Stage.Match));
        }

        [Test]
        public void CommandsAreTheSameAfterASecondTrip()
        {
            var c = new RobotCommand { velocity = new UnityEngine.Vector2(3.21f, -4.5f), yawRate = -6.9f, intake = true, shooter = ShooterAction.Eject, climb = ClimbCommand.Up };
            RobotCommand once = Commands.Squeeze(c);
            Assert.That((once.velocity - c.velocity).magnitude, Is.LessThan(0.001f));
            Assert.That(once.yawRate, Is.EqualTo(c.yawRate).Within(0.001f));
            Assert.That((once.intake, once.shooter, once.climb), Is.EqualTo((true, ShooterAction.Eject, ClimbCommand.Up)));
            Assert.That(Commands.Squeeze(once), Is.EqualTo(once));
        }
    }
}
