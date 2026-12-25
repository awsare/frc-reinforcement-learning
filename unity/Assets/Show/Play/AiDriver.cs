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

        public void Script(Robot robot)
        {
            Release(robot);
            robot.Driver.enabled = true;
        }

        public void Play(Robot robot, AiLevels.Level level, bool duel) => Play(robot, level.Model(duel), level.sure, level.share);

        void Play(Robot robot, ModelAsset model, bool sure, bool share)
        {
            if (model == null) { Script(robot); return; }
            Release(robot);
            robot.PlayedByPolicy = true;
            var behavior = robot.GetComponent<BehaviorParameters>();
            behavior.InferenceDevice = InferenceDevice.Burst;
            behavior.DeterministicInference = sure; // before the model: robots with the same one share the first robot's setting
            behavior.Model = model;
            behavior.BehaviorType = BehaviorType.InferenceOnly;
            var agent = robot.GetComponent<RobotAgent>();
            agent.ShareCargo = share;
            agent.enabled = true;
            trained.Add(agent);
        }

        /// <summary>Leaves the robot for a person to drive.</summary>
        public void Release(Robot robot)
        {
            var agent = robot.GetComponent<RobotAgent>();
            trained.Remove(agent);
            agent.enabled = false;
            robot.PlayedByPolicy = false;
            robot.Driver.enabled = false;
            robot.Command = default;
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
