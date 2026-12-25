using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Show
{
    public enum Talk { Off, StartAndEnd, KeyMoments, Nonstop }

    /// <summary>
    /// Follows the match and calls it over the arena speakers. Things worth saying are queued with an
    /// importance and an expiry, so it always talks about the best recent moment and never about old news.
    /// </summary>
    public class Announcer : MonoBehaviour
    {
        // How much a line matters. Higher ones win, and the top ones cut off small talk.
        const int Chatter = 0, Small = 1, Play = 2, Big = 3, Clock = 4, Result = 5;

        class Wish { public string key; public int weight; public float expires; }
        class Tally { public int row; public float lastScore = -99f, lastTold = -99f, pushing; }

        [SerializeField] Field field;
        [SerializeField] AnnouncerLines lines;
        [SerializeField] SoundBooth booth;

        readonly List<Wish> wishes = new List<Wish>();
        readonly Dictionary<Cargo, (Robot by, float distance, float time)> shots = new Dictionary<Cargo, (Robot, float, float)>();
        readonly Dictionary<Robot, Tally> tallies = new Dictionary<Robot, Tally>();
        readonly Dictionary<Robot, (ClimbState state, Rung rung)> climbs = new Dictionary<Robot, (ClimbState, Rung)>();
        readonly Dictionary<string, float> lastSaid = new Dictionary<string, float>();
        readonly List<Cargo> landed = new List<Cargo>();
        AudioSource source;
        int speaking = -1, leader, biggestGap;
        float speechEnds, quietUntil, lastTime;
        bool finished;

        public static Talk Amount { get; set; } = Talk.Nonstop;
        public static float Volume { get; set; } = 0.9f;

        /// <summary>Off while the menu is showing.</summary>
        public bool Live { get; set; } = true;
        /// <summary>One robot alone on the field.</summary>
        public bool Solo { get; set; }
        public bool Speaking => Time.time < speechEnds;
        /// <summary>What is being said, for captions.</summary>
        public string Caption { get; private set; } = "";
        /// <summary>Raised with the key and the words of each line.</summary>
        public event Action<string, string> Said;
        public AnnouncerLines Lines => lines;

        public void Configure(Field target, AnnouncerLines script, SoundBooth sounds)
        {
            field = target;
            lines = script;
            booth = sounds;
        }

        void Awake()
        {
            source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            // A big room heard through big speakers.
            var echo = gameObject.AddComponent<AudioEchoFilter>();
            echo.delay = 95f;
            echo.decayRatio = 0.22f;
            echo.wetMix = 0.28f;
            var room = gameObject.AddComponent<AudioReverbFilter>();
            room.reverbPreset = AudioReverbPreset.User;
            room.dryLevel = 0f;
            room.room = -1300f;
            room.roomHF = -900f;
            room.decayTime = 1.9f;
            room.reverbLevel = -500f;
            room.reverbDelay = 0.04f;
        }

        void Start()
        {
            field.WasReset += Forget;
            field.CargoScored += Scored;
            field.Match.FoulCalled += Foul;
            foreach (Robot r in field.GetComponentsInChildren<Robot>(true)) Meet(r);
            Forget();
        }

        void Meet(Robot r)
        {
            tallies[r] = new Tally();
            r.Shot += Shot;
            r.PickedUp += PickedUp;
            if (r.TryGetComponent(out RobotSound sound)) sound.Hit += Hit;
        }

        void Forget()
        {
            wishes.Clear();
            shots.Clear();
            climbs.Clear();
            foreach (Tally t in tallies.Values) (t.row, t.lastScore, t.lastTold, t.pushing) = (0, -99f, -99f, 0f);
            leader = biggestGap = 0;
            finished = false;
            lastTime = field.Match ? field.Match.TimeLeft : 0f;
        }

        // ---- Talking ----

        /// <summary>Says a line right now, over anything else. Returns it, or an empty line if there is none.</summary>
        public AnnouncerLines.Line SayNow(string key)
        {
            if (Amount == Talk.Off || lines == null || !lines.Has(key)) return default;
            return Speak(key, Result);
        }

        void Want(string key, int weight, float freshFor, float every = 0f)
        {
            if (lines == null || !Live || !lines.Has(key)) return;
            string kind = key.Split('.')[0];
            if (every > 0f && lastSaid.TryGetValue(kind, out float last) && Time.time - last < every) return;
            wishes.RemoveAll(w => w.key == key);
            wishes.Add(new Wish { key = key, weight = weight, expires = Time.time + freshFor });
        }

        AnnouncerLines.Line Speak(string key, int weight)
        {
            AnnouncerLines.Line line = lines.Pick(key);
            source.Stop();
            source.clip = line.clip;
            source.volume = Volume;
            source.Play();
            speaking = weight;
            Caption = line.text;
            lastSaid[key.Split('.')[0]] = Time.time;
            speechEnds = Time.time + (line.clip ? line.clip.length : 0f);
            quietUntil = speechEnds + (Amount == Talk.Nonstop ? UnityEngine.Random.Range(0.25f, 0.9f) : UnityEngine.Random.Range(1.5f, 3f));
            Said?.Invoke(key, line.text);
            return line;
        }

        int LeastWorthSaying => Amount == Talk.Nonstop ? Chatter : Amount == Talk.KeyMoments ? Play : Amount == Talk.StartAndEnd ? Clock : 99;

        void Update()
        {
            if (!Speaking && speaking >= 0)
            {
                speaking = -1;
                Caption = "";
            }
            booth.Duck = Mathf.MoveTowards(booth.Duck, Speaking ? 1f : 0f, Time.unscaledDeltaTime * 3f);
            if (!Live || lines == null || !field.enabled) return;
            Watch();

            wishes.RemoveAll(w => Time.time > w.expires || w.weight < LeastWorthSaying);
            Wish best = null;
            foreach (Wish w in wishes) if (best == null || w.weight > best.weight || (w.weight == best.weight && w.expires > best.expires)) best = w;
            bool free = !Speaking && Time.time > quietUntil;
            if (best == null)
            {
                if (free && Time.time > quietUntil + 1.6f && field.Match.RobotsEnabled) SmallTalk();
                return;
            }
            bool interrupt = Speaking && best.weight >= Big && speaking <= Small;
            if (!free && !interrupt && !(best.weight >= Clock && !Speaking)) return;
            wishes.Remove(best);
            Speak(best.key, best.weight);
        }

        void SmallTalk()
        {
            if (Amount != Talk.Nonstop) return;
            Match m = field.Match;
            int gap = Mathf.Abs(m.Total(Alliance.Blue) - m.Total(Alliance.Red));
            bool close = !Solo && gap <= 6 && m.TimeLeft < 90f && UnityEngine.Random.value < 0.4f;
            if (Solo && UnityEngine.Random.value < 0.5f) { quietUntil = Time.time + 4f; return; }
            string key = close ? "chatter close" : "chatter";
            if (lines.Has(key)) Speak(key, Chatter);
        }

        // ---- Watching ----

        static string Name(Robot r) => r.TryGetComponent(out RobotLook look) ? look.Nickname : r.name;

        void Shot(Robot robot, Cargo ball)
        {
            Vector3 p = robot.transform.position - field.Hub.transform.position;
            shots[ball] = (robot, new Vector2(p.x, p.z).magnitude, Time.time);
        }

        void Scored(Cargo ball, Goal goal)
        {
            if (shots.TryGetValue(ball, out var shot) && shot.by.Alliance == ball.Alliance)
            {
                shots.Remove(ball);
                Tally t = tallies[shot.by];
                string name = Name(shot.by);
                t.row++;
                bool second = Time.time - t.lastScore < 2.5f;
                t.lastScore = Time.time;
                wishes.RemoveAll(w => w.key == "score." + name);
                if (goal == Goal.Lower) Want("low." + name, Small, 1.5f, 8f);
                else if (shot.distance > 4.8f) Want("long." + name, Big, 2.5f, 15f);
                else if (t.row >= 6 && t.row % 3 == 0) Want("streak." + name, Big, 2.5f, 20f);
                else if (second) Want("double." + name, Play, 2.5f, 7f);
                else Want("score." + name, Play, 1.6f);
            }
            WatchLead();
        }

        void WatchLead()
        {
            Match m = field.Match;
            if (Solo || !m.RobotsEnabled) return;
            int blue = m.Total(Alliance.Blue), red = m.Total(Alliance.Red), gap = Mathf.Abs(blue - red), now = Math.Sign(blue - red);
            string ahead = now >= 0 ? "Blue" : "Red", behind = now >= 0 ? "Red" : "Blue";
            if (blue + red < 14) { if (now != 0) leader = now; return; }
            if (now == 0) Want("tied", Big, 2.5f, 12f);
            else if (leader != 0 && now != leader) Want("lead." + ahead, Big, 3f, 6f);
            else if (biggestGap >= 14 && gap <= biggestGap / 2) { Want("comeback." + behind, Big, 3f, 25f); biggestGap = gap; }
            else if (gap >= 30) Want("rout." + ahead, Play, 3f, 35f);
            else if (gap >= 14) Want("ahead." + ahead, Play, 3f, 30f);
            if (now != 0 && now != leader) biggestGap = 0;
            if (now != 0) leader = now;
            biggestGap = Mathf.Max(biggestGap, gap);
        }

        void PickedUp(Robot robot, Cargo ball)
        {
            shots.Remove(ball);
            if (robot.Held.Count >= robot.Spec.capacity) Want("full." + Name(robot), Small, 1.2f, 7f);
            else Want("pickup." + Name(robot), Small, 1f, 6f);
        }

        void Hit(Robot robot, Robot other, Vector3 at, float strength)
        {
            if (other == null || other.Alliance == robot.Alliance || strength < 0.55f) return;
            // Both robots report the same hit. Credit the one driving into it.
            Vector3 way = other.transform.position - robot.transform.position;
            way.y = 0f;
            float mine = Vector3.Dot(robot.DriveRequest, way.normalized), theirs = -Vector3.Dot(other.DriveRequest, way.normalized);
            if (mine < 1f || mine < theirs) return;
            Want("hit." + Name(robot), Play, 1.2f, 11f);
        }

        void Foul(Alliance receiver, int points, string reason)
        {
            if (reason.Contains("hangar")) Want("hangar foul." + receiver, Big, 4f, 5f);
            else Want("foul." + receiver, Play, 3.5f, 10f);
        }

        void Watch()
        {
            Match m = field.Match;
            float now = m.TimeLeft;
            bool Passed(float mark) => lastTime > mark && now <= mark;
            if (m.RobotsEnabled || lastTime > 0f)
            {
                if (Passed(60f)) Want("minute", Clock, 3f);
                if (Passed(m.EndgameLength)) Want("endgame", Clock, 6f);
                if (Passed(10f)) Want("ten", Clock, 2.5f);
            }
            lastTime = now;

            foreach (Robot r in field.Robots)
            {
                if (!tallies.ContainsKey(r)) Meet(r); // joined after the start
                Climber c = r.Climber;
                climbs.TryGetValue(r, out var before);
                if (c.State == ClimbState.Aligning && before.state == ClimbState.Idle) Want("hangar." + Name(r), Play, 2f, 5f);
                if (c.Rung > before.rung) Want($"climb.{c.Rung}.{Name(r)}", c.Rung == Rung.Low ? Play : Big, 4f);
                climbs[r] = (c.State, c.Rung);
                WatchDefense(r);
            }

            landed.Clear();
            foreach (var s in shots) if (Time.time - s.Value.time > 1.9f) landed.Add(s.Key);
            foreach (Cargo ball in landed)
            {
                Robot by = shots[ball].by;
                shots.Remove(ball);
                if (ball.Alliance != by.Alliance || ball.State == CargoState.InHub) continue;
                tallies[by].row = 0;
                if (m.RobotsEnabled) Want("miss." + Name(by), Play, 1.2f, 6f);
            }

            if (m.Phase == MatchPhase.Finished && !finished)
            {
                finished = true;
                wishes.Clear();
                Want(Outcome(m), Result, 6f);
            }
        }

        string Outcome(Match m)
        {
            if (Solo) return "solo end";
            int blue = m.Total(Alliance.Blue), red = m.Total(Alliance.Red), gap = Mathf.Abs(blue - red);
            if (gap == 0) return "tie";
            return (gap <= 6 ? "win close." : gap >= 40 ? "win big." : "win.") + (blue > red ? "Blue" : "Red");
        }

        /// <summary>A robot with nothing to shoot that stays on a loaded opponent for a few seconds is playing defense.</summary>
        void WatchDefense(Robot r)
        {
            Tally t = tallies[r];
            bool on = false;
            if (r.Held.Count == 0 && !r.Climber.OffFloor)
                foreach (Robot o in field.Robots)
                    if (o.Alliance != r.Alliance && o.Held.Count > 0 && (o.transform.position - r.transform.position).sqrMagnitude < 1.45f * 1.45f) on = true;
            t.pushing = Mathf.Max(0f, t.pushing + (on ? Time.deltaTime : -0.6f * Time.deltaTime));
            if (t.pushing < 3f) return;
            t.pushing = 0f;
            Want("defense." + Name(r), Play, 1.5f, 18f);
        }
    }
}
