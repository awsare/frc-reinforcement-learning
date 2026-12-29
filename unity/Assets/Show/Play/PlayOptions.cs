using UnityEngine;

namespace FrcRl.Show
{
    public enum MatchKind { Team, Duel, Solo, Watch }
    public enum PlayView { Chase, DriverStation, Broadcast }
    public enum Quality { Fast, Balanced, High, Ultra }

    /// <summary>What the player picked. Remembered between runs.</summary>
    public static class PlayOptions
    {
        public static Game Game = Game.RapidReact;
        public static MatchKind Kind = MatchKind.Team;
        public static Alliance Side = Alliance.Blue;
        public static int Opponents = 1, Teammates = 2;
        /// <summary>Whether one AI robot on that side plays defense.</summary>
        public static bool TeammateDefends, OpponentDefends;
        public static PlayView View = PlayView.Chase;
        public static Quality Quality = Quality.High;
        public static Talk Talk = Talk.KeyMoments;
        public static int Volume = 8, Voice = 9;
        public static bool Captions = true, Rumble = true, Map = true;
        /// <summary>What other people see over this player's robot in online games.</summary>
        public static string Name = "";
        /// <summary>Whether to host for the internet or for this network only.</summary>
        public static bool Internet = true;

        /// <summary>False while tests run, so they never overwrite the player's settings.</summary>
        public static bool Remember = true;

        /// <summary>For runs without anybody at the controls: forgets the settings, and plays the game asked for with "-game crescendo".</summary>
        public static void ForTrial()
        {
            Remember = false;
            string[] args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-game");
            Game = i >= 0 && i + 1 < args.Length && args[i + 1] == "crescendo" ? Game.Crescendo : Game.RapidReact;
        }

        const string Key = "FrcRl.";

        public static void Load(int levels)
        {
            if (Remember)
            {
                int Get(string name, int otherwise) => PlayerPrefs.GetInt(Key + name, otherwise);
                Game = (Game)Mathf.Clamp(Get("Game", 0), 0, 1);
                Kind = (MatchKind)Mathf.Clamp(Get("Kind", 0), 0, 3);
                Side = Get("Side", 0) == 0 ? Alliance.Blue : Alliance.Red;
                Opponents = Get("Opponents", Mathf.Min(1, levels - 1));
                Teammates = Get("Teammates", Mathf.Min(2, levels - 1));
                TeammateDefends = Get("TeammateDefends", 0) == 1;
                OpponentDefends = Get("OpponentDefends", 0) == 1;
                View = (PlayView)Mathf.Clamp(Get("View", 0), 0, 2);
                Quality = (Quality)Mathf.Clamp(Get("Quality", 2), 0, 3);
                Talk = (Talk)Mathf.Clamp(Get("Announcer", 2), 0, 3);
                Volume = Mathf.Clamp(Get("Volume", 8), 0, 10);
                Voice = Mathf.Clamp(Get("Voice", 9), 0, 10);
                Captions = Get("Captions", 1) == 1;
                Rumble = Get("Rumble", 1) == 1;
                Map = Get("Map", 1) == 1;
                Name = PlayerPrefs.GetString(Key + "Name", "");
                Internet = Get("Internet", 1) == 1;
            }
            Opponents = Mathf.Clamp(Opponents, 0, levels - 1);
            Teammates = Mathf.Clamp(Teammates, 0, levels - 1);
        }

        public static void Save()
        {
            if (!Remember) return;
            void Set(string name, int value) => PlayerPrefs.SetInt(Key + name, value);
            Set("Game", (int)Game); Set("Kind", (int)Kind); Set("Side", (int)Side); Set("Opponents", Opponents); Set("Teammates", Teammates);
            Set("View", (int)View); Set("Quality", (int)Quality); Set("Announcer", (int)Talk); Set("Volume", Volume); Set("Voice", Voice);
            Set("TeammateDefends", TeammateDefends ? 1 : 0); Set("OpponentDefends", OpponentDefends ? 1 : 0);
            Set("Captions", Captions ? 1 : 0); Set("Rumble", Rumble ? 1 : 0); Set("Map", Map ? 1 : 0);
            PlayerPrefs.SetString(Key + "Name", Name);
            Set("Internet", Internet ? 1 : 0);
            PlayerPrefs.Save();
        }

        public static void ApplySound()
        {
            SoundBooth.Volume = Volume / 10f;
            Announcer.Volume = Voice / 10f;
            Announcer.Amount = Talk;
        }
    }
}
