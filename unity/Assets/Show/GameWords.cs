namespace FrcRl.Show
{
    /// <summary>What things are called in each game, wherever the player reads about them.</summary>
    public class GameWords
    {
        /// <summary>The scene to play it in.</summary>
        public string scene;
        public string name, about;
        /// <summary>What robots score, as a heading.</summary>
        public string pieces;
        public string collect, from, ready, aiming;
        /// <summary>For the match setup, solo practice and the moment the endgame starts.</summary>
        public string clock, solo, endgame;
        /// <summary>On the arena's big screens.</summary>
        public string screen, screenEndgame;
        /// <summary>What each control does, in the order of Controls.AllNames. Null for one the game has no use for.</summary>
        public string[] controls;

        public static GameWords Of(Game game) => game == Game.Crescendo ? Crescendo : RapidReact;

        static readonly GameWords RapidReact = new GameWords
        {
            scene = "Play", name = "Rapid React", about = "The 2022 game. Shoot cargo into the hub in the middle, then climb from rung to rung.",
            pieces = "CARGO", collect = "Collect cargo", from = "from the hub", ready = "In the hangar, ready to climb", aiming = "hold to aim",
            clock = "2:15 on the clock. The hangars open for the last 30 seconds.", solo = "The whole field to yourself. Score as much as you can.",
            endgame = "ENDGAME: the hangars are open", screen = "LAUNCH INTO THE FINAL MATCH", screenEndgame = "HANGARS OPEN",
            controls = new[]
            {
                "Drive, or look around while hanging", "Turn", "Hold to collect cargo", "Hold to aim at the hub", "Shoot at the upper hub", "Shoot at the lower hub", "Drop cargo",
                "Hold in the hangar to climb", "Hold for the low rung", "Hit a skill check while climbing", "Change camera", "Pause",
            },
        };

        static readonly GameWords Crescendo = new GameWords
        {
            scene = "Crescendo Play", name = "Crescendo", about = "The 2024 game. Two notes in the amp make the speaker worth more. Notes with a glowing ring are only for that alliance.",
            pieces = "NOTES", collect = "Collect a note", from = "from the speaker", ready = "At the stage, ready to climb", aiming = "hold to aim",
            clock = "2:15 on the clock. Climb the chains in the last 30 seconds.", solo = "The whole field to yourself. Score as much as you can.",
            endgame = "ENDGAME: climb the chains", screen = "TURN UP THE VOLUME", screenEndgame = "TAKE THE STAGE",
            controls = new[]
            {
                "Drive, or look around while hanging", "Turn", "Hold to collect a note", "Hold to aim at the speaker or amp", "Shoot at the speaker", "Put a note in the amp", "Drop the note",
                "Hold at the stage to climb", null, "Hit a skill check while climbing", "Change camera", "Pause",
            },
        };
    }
}
