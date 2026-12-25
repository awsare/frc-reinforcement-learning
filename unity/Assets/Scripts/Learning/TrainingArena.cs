using System;
using System.Collections.Generic;
using Unity.MLAgents;
using UnityEngine;

namespace FrcRl
{
    /// <summary>
    /// Runs many fields side by side and sets the pace: one decision every five physics steps. Options come
    /// from the command line: -fields 8 -blue 3 -red 3 -redScripts -seed 1
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class TrainingArena : MonoBehaviour
    {
        public const int StepsPerDecision = 5;
        const float SpacingX = 24f, SpacingZ = 14f;

        [Tooltip("An inactive field with six robots, copied for every match")]
        [SerializeField] GameObject template;
        [SerializeField] int fields = 1, blueRobots = 3, redRobots = 3;
        [SerializeField] bool blueScripts, redScripts;

        readonly List<TrainingMatch> matches = new List<TrainingMatch>();
        int step;

        public IReadOnlyList<TrainingMatch> Matches => matches;

        public void Configure(GameObject fieldTemplate) => template = fieldTemplate;

        void Start()
        {
            if (matches.Count > 0) return;
            string[] args = Environment.GetCommandLineArgs();
            fields = Option(args, "-fields", fields);
            blueRobots = Option(args, "-blue", blueRobots);
            redRobots = Option(args, "-red", redRobots);
            blueScripts |= Array.IndexOf(args, "-blueScripts") >= 0;
            redScripts |= Array.IndexOf(args, "-redScripts") >= 0;
            // Several copies of the program can run at once. Their port numbers differ, so their matches do too.
            int seed = Option(args, "-seed", Environment.TickCount) + 1000 * Option(args, "--mlagents-port", 0);

            Begin(fields, new Lineup { robots = blueRobots, scripted = blueScripts }, new Lineup { robots = redRobots, scripted = redScripts }, seed);
        }

        public void Begin(int count, Lineup blue, Lineup red, int seed)
        {
            var random = new System.Random(seed);
            float full = template.GetComponent<Match>().Length;
            for (int i = 0; i < count; i++)
            {
                // Spread the first matches over the clock so training always sees every part of a match.
                float length = full * (i + (float)random.NextDouble()) / count;
                AddField(blue, red, random.Next(), Mathf.Max(10f, length));
            }
        }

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
            match.Begin(blue, red, seed, firstMatchLength);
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
