using System;
using System.Collections.Generic;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Runs many fields side by side and sets the pace: one decision every five physics steps. Options come
    /// from the command line: -fields 8 -blue 3 -red 3 -redScripts -seed 1. With -duels 2, two of the fields play
    /// one robot against one, so that robots learn that as well. With -oneByOne, robots are rewarded one by one.
    /// With -scriptedFields 8, one side is scripted on eight of the fields, blue and red in turn, so that self-play
    /// always has a fixed opponent to measure itself against. With -shareCargo, partners share out loose cargo.
    /// With -defense, one robot per field learns to defend, among saved generations and scripts that do not learn.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class TrainingArena : MonoBehaviour
    {
        public const int StepsPerDecision = 5;
        const float SpacingX = 24f, SpacingZ = 14f;

        [Tooltip("An inactive field with six robots, copied for every match")]
        [SerializeField] GameObject template;
        [SerializeField] int fields = 1, blueRobots = 3, redRobots = 3, duels, scriptedFields;
        [SerializeField] bool blueScripts, redScripts;
        [Tooltip("Play with and against a robot that learns to defend")]
        [SerializeField] ModelAsset strong, weaker;

        public bool OneByOne { get; set; }
        public bool ShareCargo { get; set; }

        readonly List<TrainingMatch> matches = new List<TrainingMatch>();
        int step;

        public IReadOnlyList<TrainingMatch> Matches => matches;

        public void Configure(GameObject fieldTemplate, ModelAsset strongModel = null, ModelAsset weakerModel = null)
        {
            template = fieldTemplate;
            strong = strongModel;
            weaker = weakerModel;
        }

        void Start()
        {
            if (matches.Count > 0) return;
            string[] args = Environment.GetCommandLineArgs();
            fields = Option(args, "-fields", fields);
            blueRobots = Option(args, "-blue", blueRobots);
            redRobots = Option(args, "-red", redRobots);
            duels = Option(args, "-duels", duels);
            scriptedFields = Option(args, "-scriptedFields", scriptedFields);
            blueScripts |= Array.IndexOf(args, "-blueScripts") >= 0;
            redScripts |= Array.IndexOf(args, "-redScripts") >= 0;
            OneByOne |= Array.IndexOf(args, "-oneByOne") >= 0;
            ShareCargo |= Array.IndexOf(args, "-shareCargo") >= 0;
            // Several copies of the program can run at once. Their port numbers differ, so their matches do too.
            int seed = Option(args, "-seed", Environment.TickCount) + 1000 * Option(args, "--mlagents-port", 0);

            if (Array.IndexOf(args, "-defense") >= 0)
            {
                BeginDefense(fields, seed, Option(args, "-duels", fields / 4));
                return;
            }
            Begin(fields, new Lineup { robots = blueRobots, scripted = blueScripts }, new Lineup { robots = redRobots, scripted = redScripts }, seed, duels, scriptedFields);
        }

        /// <summary>Starts the fields. Some of them can be one robot against one.</summary>
        public void Begin(int count, Lineup blue, Lineup red, int seed, int duels = 0, int scripted = 0)
        {
            int scriptedSoFar = 0;
            var random = new System.Random(seed);
            float full = template.GetComponent<Match>().Length;
            for (int i = 0; i < count; i++)
            {
                // Spread the first matches over the clock so training always sees every part of a match.
                float length = full * (i + (float)random.NextDouble()) / count;
                bool duel = Picks(i, duels, count), script = Picks(i, scripted, count);
                Lineup b = blue, r = red;
                if (duel) b.robots = r.robots = 1;
                if (script && scriptedSoFar++ % 2 == 0) r.scripted = true;
                else if (script) b.scripted = true;
                TrainingMatch match = AddField(b, r, random.Next(), Mathf.Max(10f, length));
                match.StatsName = (duel ? "Duel" : "Match") + (script ? " against scripts" : "");
            }
        }

        /// <summary>
        /// Starts fields where one robot learns to defend. Mostly with and against the strongest generation, sometimes a
        /// weaker one or scripts, so that it does not only learn one opponent's habits. Some are one against one, and
        /// in some both alliances have a defender.
        /// </summary>
        public void BeginDefense(int count, int seed, int duels)
        {
            OneByOne = ShareCargo = true;
            // Before any field is copied, because robots with the same model share the setting of the first one.
            foreach (var behavior in template.GetComponentsInChildren<BehaviorParameters>(true)) behavior.DeterministicInference = true;
            var random = new System.Random(seed);
            float full = template.GetComponent<Match>().Length;
            for (int i = 0; i < count; i++)
            {
                double who = random.NextDouble();
                bool duel = Picks(i, duels, count), both = !duel && random.NextDouble() < 0.15;
                int robots = duel ? 1 : 3;
                var own = new Lineup { robots = robots, model = random.NextDouble() < 0.85 ? strong : weaker, defends = true };
                var other = new Lineup { robots = robots, model = who < 0.6 ? strong : weaker, scripted = who > 0.8, defends = both };
                bool blue = random.Next(2) == 0;
                TrainingMatch match = AddField(blue ? own : other, blue ? other : own, random.Next(), Mathf.Max(10f, full * (i + (float)random.NextDouble()) / count));
                foreach (RobotAgent agent in match.Agents) agent.AvoidPins = agent.Robot.Defends;
                match.StatsName = (duel ? "Defense 1v1" : both ? "Two defenders" : "Defense") + (who < 0.6 ? "" : who < 0.8 ? " against a weaker team" : " against scripts");
            }
        }

        /// <summary>Picks some of the fields, spread evenly, because their matches are spread over the clock.</summary>
        static bool Picks(int field, int wanted, int count) => field * wanted / count != (field + 1) * wanted / count;

        /// <summary>Starts one more field beside the others.</summary>
        public TrainingMatch AddField(Lineup blue, Lineup red, int seed, float firstMatchLength)
        {
            Academy.Instance.AutomaticSteppingEnabled = false; // it would communicate on every physics step
            const int Columns = 8;
            int i = matches.Count;
            GameObject copy = Instantiate(template, new Vector3(i % Columns * SpacingX, 0f, i / Columns * SpacingZ), Quaternion.identity, transform);
            copy.name = $"Field {i + 1}";
            copy.SetActive(true);
            foreach (Rigidbody body in copy.GetComponentsInChildren<Rigidbody>()) body.interpolation = RigidbodyInterpolation.None;
            var match = copy.AddComponent<TrainingMatch>();
            match.OneByOne = OneByOne;
            match.Begin(blue, red, seed, firstMatchLength);
            foreach (RobotAgent agent in match.Agents) agent.ShareCargo = ShareCargo;
            matches.Add(match);
            return match;
        }

        void FixedUpdate()
        {
            if (step++ % StepsPerDecision != 0) return;
            foreach (TrainingMatch m in matches) m.Tick();
            Academy.Instance.EnvironmentStep();
        }

        static int Option(string[] args, string name, int otherwise)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length && int.TryParse(args[i + 1], out int value) ? value : otherwise;
        }
    }
}
