using System.Collections.Generic;
using Unity.InferenceEngine;
using Unity.MLAgents;
using Unity.MLAgents.Policies;
using UnityEngine;

namespace FrcRl.Show
{
    /// <summary>Hands each robot to a trained model, to its script, or to nobody.</summary>
    [DefaultExecutionOrder(-20)]
    public class AiDriver : MonoBehaviour
    {
        [SerializeField] Field field;

        readonly List<RobotAgent> trained = new List<RobotAgent>();
        int step;

        public int Trained => trained.Count;
        public void Configure(Field target) => field = target;

        /// <summary>Lets the script drive. In Crescendo that is all there is, and any robot can be told to defend.</summary>
        public void Script(Robot robot, bool defend = false)
        {
            Release(robot);
            if (field.Game == Game.Crescendo)
            {
                robot.Defends = defend;
                robot.Driver.Role = defend ? BotRole.Defender : BotRole.Scorer;
            }
            robot.Driver.enabled = true;
        }

        public void Play(Robot robot, AiLevels.Level level, bool duel) => Play(robot, level.Model(duel), level.sure, level.share);

        /// <summary>The robot trained to hold the opponents back. It leaves its partners first pick of the cargo, and lets go
        /// of opponents before a pin is called.</summary>
        public void Defend(Robot robot, ModelAsset model)
        {
            Play(robot, model, true, true);
            robot.Defends = robot.GetComponent<RobotAgent>().AvoidPins = true;
        }

        void Play(Robot robot, ModelAsset model, bool sure, bool share)
        {
            if (model == null || !robot.TryGetComponent(out RobotAgent agent)) { Script(robot); return; }
            Release(robot);
            robot.PlayedByPolicy = true;
            var behavior = robot.GetComponent<BehaviorParameters>();
            behavior.InferenceDevice = InferenceDevice.Burst;
            behavior.DeterministicInference = sure; // before the model: robots with the same one share the first robot's setting
            behavior.Model = model;
            behavior.BehaviorType = BehaviorType.InferenceOnly;
            agent.ShareCargo = share;
            agent.enabled = true;
            trained.Add(agent);
        }

        /// <summary>Leaves the robot for a person to drive.</summary>
        public void Release(Robot robot)
        {
            if (robot.TryGetComponent(out RobotAgent agent))
            {
                trained.Remove(agent);
                agent.enabled = agent.AvoidPins = false;
            }
            robot.PlayedByPolicy = robot.Defends = false;
            robot.Driver.enabled = false;
            robot.Command = default;
        }

        /// <summary>
        /// Lets the trained robots think once and throws the answer away. The first time is slow, so this is done
        /// before the match starts.
        /// </summary>
        public void WarmUp()
        {
            if (trained.Count == 0) return;
            foreach (RobotAgent a in trained) a.RequestDecision();
            Academy.Instance.AutomaticSteppingEnabled = false;
            Academy.Instance.EnvironmentStep();
            foreach (RobotAgent a in trained) a.Robot.Command = default;
        }

        void FixedUpdate()
        {
            if (step++ % TrainingArena.StepsPerDecision != 0 || trained.Count == 0 || !field.enabled || !field.Match.RobotsEnabled) return;
            foreach (RobotAgent a in trained) a.RequestDecision();
            Academy.Instance.AutomaticSteppingEnabled = false;
            Academy.Instance.EnvironmentStep();
        }
    }
}
