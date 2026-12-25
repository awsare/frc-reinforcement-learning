using System;
using System.Linq;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using UnityEngine;
using UnityEngine.InputSystem;

namespace FrcRl
{
    /// <summary>
    /// Lets each alliance be played by the scripts or by any saved generation of trained robots, to compare
    /// early and late ones. Generations are the models in Assets/Resources/Generations, which
    /// training/generations.py fills from a training run. They play as the hardest trained level in the game does: always
    /// their best move, and partners leave each other's cargo alone.
    /// </summary>
    [DefaultExecutionOrder(-20)]
    public class GenerationPicker : MonoBehaviour
    {
        const string Folder = "Generations";
        const int Scripts = -1;

        [SerializeField] Field field;
        [SerializeField] KeyboardDriver keyboard;

        readonly int[] chosen = { Scripts, Scripts };
        ModelAsset[] generations = Array.Empty<ModelAsset>();
        int step;

        public int Count => generations.Length;
        public int Chosen(Alliance side) => chosen[(int)side];

        public void Configure(Field target, KeyboardDriver driver)
        {
            field = target;
            keyboard = driver;
        }

        void Awake() => generations = Resources.LoadAll<ModelAsset>(Folder).OrderBy(m => m.name, StringComparer.Ordinal).ToArray();

        /// <summary>Who is playing an alliance, for the display.</summary>
        public string Describe(Alliance side)
        {
            int i = chosen[(int)side];
            if (i == Scripts) return "scripted";
            string steps = generations[i].name.Split('_').Last();
            return $"generation {i + 1} of {Count}" + (long.TryParse(steps, out long n) ? $", {n / 1e6:0.0}M steps" : "");
        }

        /// <summary>Hands an alliance to a generation, counted from 0, or to the scripts with -1.</summary>
        public void Choose(Alliance side, int generation)
        {
            if (generation < Scripts || generation >= Count) return;
            chosen[(int)side] = generation;
            foreach (Robot robot in field.Robots)
            {
                if (robot.Alliance != side) continue;
                bool byHand = keyboard.Manual && keyboard.Robot == robot;
                robot.PlayedByPolicy = generation != Scripts;
                robot.Driver.enabled = !robot.PlayedByPolicy && !byHand;
                if (!byHand) robot.Command = default;

                var behavior = robot.GetComponent<BehaviorParameters>();
                var agent = robot.GetComponent<RobotAgent>();
                if (robot.PlayedByPolicy)
                {
                    behavior.InferenceDevice = InferenceDevice.Burst;
                    behavior.DeterministicInference = true; // before the model: robots with the same one share the first robot's setting
                    behavior.Model = generations[generation];
                    behavior.BehaviorType = BehaviorType.InferenceOnly;
                }
                agent.ShareCargo = robot.PlayedByPolicy;
                agent.enabled = robot.PlayedByPolicy;
            }
        }

        void Update()
        {
            Keyboard keys = Keyboard.current;
            if (keys == null || Count == 0) return;
            int way = keys.shiftKey.isPressed ? -1 : 1;
            if (keys.digit1Key.wasPressedThisFrame) Move(Alliance.Blue, way);
            if (keys.digit2Key.wasPressedThisFrame) Move(Alliance.Red, way);
        }

        void Move(Alliance side, int way)
        {
            int options = Count + 1; // the scripts come before the first generation
            Choose(side, (chosen[(int)side] + 1 + way + options) % options - 1);
        }

        void FixedUpdate()
        {
            if (step++ % TrainingArena.StepsPerDecision != 0 || (chosen[0] == Scripts && chosen[1] == Scripts)) return;
            if (!field.Match.RobotsEnabled) return;
            foreach (Robot robot in field.Robots)
                if (robot.PlayedByPolicy && !(keyboard.Manual && keyboard.Robot == robot)) robot.GetComponent<RobotAgent>().RequestDecision();
            Academy.Instance.AutomaticSteppingEnabled = false;
            Academy.Instance.EnvironmentStep();
        }
    }
}
