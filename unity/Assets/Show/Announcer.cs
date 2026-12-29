using System;
using System.Collections.Generic;
using UnityEngine;

namespace FrcRl.Show
{
    public enum Talk { Off, StartAndEnd, KeyMoments, Nonstop }

    /// <summary>
    /// Follows the match and calls it over the arena speakers. Things worth saying are queued with an
    /// importance and an expiry, so it always talks about the best recent moment and never about old news.
    /// Between lines it leaves room for the match: ordinary scoring waits out a pause, big moments only a short one.
    /// </summary>
    public class Announcer : MonoBehaviour
    {
        // How much a line matters. Higher ones win, and the top ones cut off small talk.
        const int Chatter = 0, Play = 2, Big = 3, Clock = 4, Result = 5;

        class Wish { public string key; public int weight; public float expires; }
        class Tally { public int row, points; public float lastUpper = -99f, pushing; }

        [SerializeField] Field field;
        [SerializeField] AnnouncerLines lines;
        [SerializeField] SoundBooth booth;

        readonly List<Wish> wishes = new List<Wish>();
        readonly Dictionary<Cargo, (Robot by, float distance, float time, bool pressed)> shots = new Dictionary<Cargo, (Robot, float, float, bool)>();
        readonly Dictionary<Robot, Tally> tallies = new Dictionary<Robot, Tally>();
        readonly Dictionary<Robot, (ClimbState state, Rung rung)> climbs = new Dictionary<Robot, (ClimbState, Rung)>();
        readonly Dictionary<string, float> lastSaid = new Dictionary<string, float>();
        readonly List<Cargo> landed = new List<Cargo>();
        // In Crescendo: whose speaker is turned up, and who put the last note in each amp and when.
        readonly bool[] loud = new bool[2];
        readonly (Robot by, float at)[] lastAmp = new (Robot, float)[2];
        AudioSource source;
        int speaking = -1, leader, biggestGap, run;
        Alliance runner;
        float speechEnds, quietUntil, lastTime, lastStanding;
        bool finished;

        public static Talk Amount { get; set; } = Talk.KeyMoments;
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
        }

        void Forget()
        {
            wishes.Clear();
            shots.Clear();
            climbs.Clear();
            foreach (Tally t in tallies.Values) (t.row, t.points, t.lastUpper, t.pushing) = (0, 0, -99f, 0f);
            leader = biggestGap = run = 0;
            Array.Clear(loud, 0, 2);
            Array.Clear(lastAmp, 0, 2);
            finished = false;
            lastStanding = Time.time;
            lastTime = field.Match ? field.Match.TimeLeft : 0f;
        }

        // ---- Talking ----

        /// <summary>Says a line right now, over anything else. Returns it, or an empty line if there is none.</summary>
        public AnnouncerLines.Line SayNow(string key, Func<AnnouncerLines.Line, bool> fits = null)
        {
            if (Amount == Talk.Off || lines == null || !lines.Has(key)) return default;
            return Speak(key, Result, fits);
        }

        void Want(string key, int weight, float freshFor, float every = 0f)
        {
            if (lines == null || !Live || !lines.Has(key)) return;
            string kind = key.Split('.')[0];
            if (every > 0f && lastSaid.TryGetValue(kind, out float last) && Time.time - last < every) return;
            wishes.RemoveAll(w => w.key == key);
            wishes.Add(new Wish { key = key, weight = weight, expires = Time.time + freshFor });
        }

        AnnouncerLines.Line Speak(string key, int weight, Func<AnnouncerLines.Line, bool> fits = null)
        {
            AnnouncerLines.Line line = lines.Pick(key, fits);
            source.Stop();
            source.clip = line.clip;
            source.volume = Volume;
            source.Play();
            speaking = weight;
            Caption = line.text;
            lastSaid[key.Split('.')[0]] = Time.time;
            speechEnds = Time.time + (line.clip ? line.clip.length : 0f);
            quietUntil = speechEnds + (Amount == Talk.Nonstop ? UnityEngine.Random.Range(1f, 2.5f) : UnityEngine.Random.Range(4f, 7f));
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
            if (best == null)
            {
                if (!Speaking && field.Match.RobotsEnabled) FillSilence();
                return;
            }
            bool ready = best.weight >= Clock ? !Speaking : best.weight == Big ? !Speaking && Time.time > speechEnds + (Amount == Talk.Nonstop ? 1f : 2.5f) : !Speaking && Time.time > quietUntil;
            bool interrupt = Speaking && best.weight >= Big && speaking == Chatter;
            if (!ready && !interrupt) return;
            wishes.Remove(best);
            Speak(best.key, best.weight);
        }

        /// <summary>After a long quiet stretch, says where the match stands. Only the talkative setting adds small talk.</summary>
        void FillSilence()
        {
            float quiet = Time.time - speechEnds;
            if (!Solo && quiet > (Amount == Talk.Nonstop ? 5f : 9f) && Time.time - lastStanding > 28f && Standing() is string key)
            {
                lastStanding = Time.time;
                Speak(key, Chatter);
            }
            else if (Amount == Talk.Nonstop && quiet > 6f && lines.Has("chatter")) Speak("chatter", Chatter);
        }

        /// <summary>A line for the score right now, or null when there is nothing to say about it yet.</summary>
        string Standing()
        {
            int blue = field.Match.Total(Alliance.Blue), red = field.Match.Total(Alliance.Red), gap = Mathf.Abs(blue - red);
            if (Amount < Talk.KeyMoments || blue + red < 14) return null;
            string key = gap <= 6 ? "chatter close" : gap < 10 ? null : $"by {(gap >= 30 ? 30 : gap >= 20 ? 20 : 10)}.{(blue > red ? "Blue" : "Red")}";
            return key != null && lines.Has(key) ? key : null;
        }

        // ---- Watching ----

        static string Name(Robot r) => r.TryGetComponent(out RobotLook look) ? look.Nickname : r.name;

        void Shot(Robot robot, Cargo ball)
        {
            Vector3 p = robot.transform.position - field.Goals.Target(Goal.Upper, robot.Alliance);
            shots[ball] = (robot, new Vector2(p.x, p.z).magnitude, Time.time, Pressed(robot));
        }

        /// <summary>True with an opponent right next to the robot.</summary>
        bool Pressed(Robot robot)
        {
            foreach (Robot o in field.Robots)
                if (o.Alliance != robot.Alliance && !o.Climber.OffFloor && (o.transform.position - robot.transform.position).sqrMagnitude < 1.35f * 1.35f) return true;
            return false;
        }

        void Scored(Cargo ball, Goal goal)
        {
            if (shots.TryGetValue(ball, out var shot) && shot.by.Alliance == ball.Alliance)
            {
                shots.Remove(ball);
                Tally t = tallies[shot.by];
                string name = Name(shot.by);
                t.row++;
                bool upper = goal == Goal.Upper, second = upper && Time.time - t.lastUpper < 2.5f; // the lines say how many points it was
                if (upper) t.lastUpper = second ? -99f : Time.time;
                wishes.RemoveAll(w => w.key == "score." + name);
                int before = t.points;
                t.points += ball.Worth;
                bool Reached(int mark) => before < mark && t.points >= mark;
                bool notes = field.Speakers, isLoud = notes && ball.Worth == CrescendoSpec.LoudPoints;
                if (notes && !upper) lastAmp[(int)ball.Alliance] = (shot.by, Time.time);
                // The rarest thing that fits comes first. Each kind then rests for a while, so the calls keep changing.
                if (!Solo && field.Match.TimeLeft < 15f && Gap <= 8 && Rested("clutch", 8f)) Want("clutch." + name, Play, 2.5f);
                else if (Reached(40)) Want("points 40." + name, Play, 5f);
                else if (Reached(20)) Want("points 20." + name, Play, 5f);
                else if (upper && shot.pressed && Rested("pressure", 40f)) Want("pressure." + name, Play, 2.5f);
                else if (isLoud && Rested("loud", 6f)) Want("loud." + name, Play, 2f);
                else if (upper && shot.distance > (notes ? 3.8f : 4.8f) && Rested("long", 15f)) Want("long." + name, Play, 2.5f);
                else if (t.row >= 5 && Rested("streak", 32f)) Want("streak." + name, Play, 2.5f);
                else if (second && !notes && Rested("double", 9f)) Want("double." + name, Play, 2.5f);
                else if (upper && shot.distance < 1.7f && Rested("close", 25f)) Want("close." + name, Play, 1.4f);
                else if (isLoud) Want("loud." + name, Play, 1.4f);
                else if (upper) Want("score." + name, Play, 1.4f);
                else if (notes) { if (!field.Speakers.IsLoud(ball.Alliance) && Rested("amp", 12f)) Want("amp." + name, Play, 1.4f); }
                else if (Rested("lower", 12f)) Want("lower." + name, Play, 1.4f);
            }
            if (ball.Alliance != runner) (runner, run) = (ball.Alliance, 0);
            run += ball.Worth;
            if (!Solo && run >= 12 && field.Match.RobotsEnabled)
            {
                run = 0;
                Want("run." + runner, Play, 4f, 25f);
            }
            WatchLead();
        }

        int Gap => Mathf.Abs(field.Match.Total(Alliance.Blue) - field.Match.Total(Alliance.Red));

        /// <summary>True if this kind of line has not been heard for some seconds.</summary>
        bool Rested(string kind, float seconds) => !lastSaid.TryGetValue(kind, out float last) || Time.time - last >= seconds;

        void WatchLead()
        {
            Match m = field.Match;
            if (Solo || !m.RobotsEnabled) return;
            int blue = m.Total(Alliance.Blue), red = m.Total(Alliance.Red), gap = Mathf.Abs(blue - red), now = Math.Sign(blue - red);
            string ahead = now >= 0 ? "Blue" : "Red", behind = now >= 0 ? "Red" : "Blue";
            if (blue + red < 14) { if (now != 0) leader = now; return; }
            if (now == 0) Want("tied", Big, 4f, 20f);
            else if (leader != 0 && now != leader) Want("lead." + ahead, Big, 4f, 12f);
            else if (biggestGap >= 14 && gap <= biggestGap / 2) { Want("comeback." + behind, Big, 4f, 25f); biggestGap = gap; }
            if (now != 0 && now != leader) biggestGap = 0;
            if (now != 0) leader = now;
            biggestGap = Mathf.Max(biggestGap, gap);
        }

        void PickedUp(Robot robot, Cargo ball) => shots.Remove(ball);

        void Foul(Alliance receiver, int points, string reason)
        {
            if (reason.Contains("hangar")) Want("hangar foul." + receiver, Big, 5f, 8f);
            else if (points == FieldSpec.FoulPoints) Want("foul points." + receiver, Big, 5f, 15f);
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

            if (field.Speakers) WatchAmps();
            foreach (Robot r in field.Robots)
            {
                if (!tallies.ContainsKey(r)) Meet(r); // joined after the start
                Climber c = r.Climber;
                climbs.TryGetValue(r, out var before);
                if (c.Rung > before.rung) Want($"climb.{c.Rung}.{Name(r)}", Big, 7f);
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
            }

            if (m.Phase == MatchPhase.Finished && !finished)
            {
                finished = true;
                wishes.Clear();
                Want(Outcome(m), Result, 6f);
            }
        }

        /// <summary>Says when a speaker is turned up, and by whom if that was heard of just now.</summary>
        void WatchAmps()
        {
            for (int i = 0; i < 2; i++)
            {
                bool now = field.Speakers.IsLoud((Alliance)i);
                if (now && !loud[i])
                {
                    wishes.RemoveAll(w => w.key.StartsWith("amp."));
                    if (lastAmp[i].by && Time.time - lastAmp[i].at < 1f && UnityEngine.Random.value < 0.6f) Want("amplify." + Name(lastAmp[i].by), Big, 3f);
                    else Want("amplified." + (Alliance)i, Big, 3f);
                }
                loud[i] = now;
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
