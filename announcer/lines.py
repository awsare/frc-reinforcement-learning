"""Everything the announcer can say. record.py turns this into sound clips.

A key says when a line fits, like "score.Comet" or "lead.Blue". Excitement runs from 0 (calm) to 1 (shouting).
"""
ROBOTS = {"Comet": "Blue", "Badger": "Blue", "Glacier": "Blue", "Viper": "Red", "Rhino": "Red", "Ember": "Red"}

INTRO = {
    "Comet": "In the first blue station, fast, bright and hard to catch. Give it up for Comet!",
    "Badger": "Next on the blue alliance, the robot that never backs down. Here comes Badger!",
    "Glacier": "And rounding out the blue alliance, cool under pressure. Make some noise for Glacier!",
    "Viper": "For the red alliance, quick to strike and quicker to score. This is Viper!",
    "Rhino": "Also on red, nobody wants to stand in front of this one. Say hello to Rhino!",
    "Ember": "And finishing the red alliance, always burning, always moving. It's Ember!",
}

PER_ROBOT = {
    "score": (0.6, ["{r} scores in the upper hub!", "That's two more points from {r}!", "Right down the middle by {r}!", "Nothing but net for {r}!", "{r} shoots, and it's good!"]),
    "double": (0.8, ["{r} drops both of them in!", "Two shots, two goals, {r} makes it look easy!", "Back to back goals from {r}!"]),
    "streak": (0.95, ["{r} cannot miss right now!", "Somebody slow down {r}, that robot is on fire!", "Unbelievable shooting from {r}!"]),
    "long": (0.95, ["From way downtown, {r} hits it!", "What a shot! {r} scores from long range!"]),
    "low": (0.45, ["{r} takes the easy point in the lower hub.", "{r} drops one in down low."]),
    "miss": (0.5, ["Oh, that one rims out for {r}.", "{r} fires, and it's off the mark.", "No good this time for {r}."]),
    "pickup": (0.35, ["{r} picks up another one.", "{r} scoops up the cargo.", "Nice pickup there by {r}."]),
    "full": (0.45, ["{r} is loaded up with two.", "{r} has a full load and is looking to shoot."]),
    "hit": (0.75, ["Big hit from {r}!", "{r} is throwing some weight around out there!", "Oh! {r} comes in hard!"]),
    "defense": (0.6, ["{r} is playing some serious defense.", "{r} is not giving up any space at all."]),
    "hangar": (0.6, ["{r} is heading for the hangar.", "{r} is lining up for the climb."]),
    "climb.Low": (0.6, ["{r} is up on the low rung, that's four points!"]),
    "climb.Mid": (0.65, ["{r} grabs the mid rung, that's six points!"]),
    "climb.High": (0.85, ["{r} swings up to the high rung! Ten points!"]),
    "climb.Traversal": (1.0, ["{r} makes it to the traversal rung! Fifteen points!", "All the way to the top! {r} reaches the traversal rung!"]),
}

PER_ALLIANCE = {
    "lead": (0.8, ["And {a} takes the lead!", "The {a} alliance moves in front!", "We have a new leader, and it's {a}!"]),
    "ahead": (0.5, ["The {a} alliance is starting to pull away.", "{a} is building a comfortable lead here."]),
    "rout": (0.6, ["This one is getting away from everybody except {a}.", "The {a} alliance is putting on a clinic."]),
    "comeback": (0.85, ["Don't count them out, {a} is closing the gap!", "Here comes the {a} alliance, this is a game again!"]),
    "foul": (0.5, ["The referees call a foul, and the points go to {a}.", "That's a penalty. {a} picks up some free points.", "Careful out there, that contact gives points to {a}."]),
    "hangar foul": (0.7, ["Contact in the hangar! That's a traversal climb awarded to {a}!"]),
    "win": (0.95, ["That's the match! The {a} alliance wins!", "Your winner, the {a} alliance!", "It's all over, and {a} takes it!"]),
    "win close": (1.0, ["What a finish! {a} wins it by the smallest of margins!", "You could not ask for a closer match! {a} survives!"]),
    "win big": (0.9, ["A dominant performance! {a} wins going away!", "No doubt about this one, {a} takes it in style!"]),
}

GENERAL = {
    "welcome": (0.7, ["Welcome to the finals of Rapid React!", "Six robots, one hub, and a building full of fans. Let's play Rapid React!", "Ladies and gentlemen, it is time for another match!"]),
    "welcome duel": (0.7, ["One on one, robot against robot. There is nowhere to hide!", "It's a head to head showdown on the big field!"]),
    "welcome solo": (0.5, ["The field is all yours. Let's see how many you can score!", "Practice time. Just one robot, and a lot of cargo to pick up."]),
    "ready": (0.8, ["Drivers, get ready!", "Robots are set, and drivers, get your hands on the controls!"]),
    "countdown": (0.8, ["Three! Two! One! Go!"]),
    "tied": (0.8, ["We are all tied up!", "It's a tie game, folks!", "Dead even, you couldn't draw it up any better!"]),
    "minute": (0.6, ["One minute left on the clock!", "We're down to the final sixty seconds!"]),
    "endgame": (0.9, ["Thirty seconds left! It's time to climb!", "This is the endgame! Hang now, or keep on scoring?", "Endgame! The hangars are open!"]),
    "ten": (0.95, ["Ten seconds to go!", "Just ten seconds left, it's now or never!"]),
    "tie": (0.9, ["It's a tie! Nobody wants to lose this one!", "After all of that, we finish dead even!"]),
    "solo end": (0.7, ["And that's time! Let's take a look at your score!", "There's the buzzer. Nice driving out there!"]),
    "chatter": (0.4, [
        "Remember, the upper hub is worth two points, and the lower hub is worth just one.",
        "Those balls come right back out of the hub, so stay close if you want an easy one.",
        "Every trip across the field costs time, and time is points.",
        "It is getting crowded around that hub.",
        "Listen to this crowd, they are loving it!",
        "You can only carry two at a time, so every pickup matters.",
        "A lot of traffic in the middle of the field right now.",
        "Watch the launch pads. Touch a robot in there and it will cost you.",
        "The driving out here today has been something special.",
        "Good teams score. Great teams know when to stop scoring and climb.",
        "Keep an eye on the clock, this match is moving fast.",
        "You can hear those motors working hard down there.",
        "That's how you share the field, everybody has a job to do.",
        "There's plenty of cargo on the floor for whoever wants it most.",
    ]),
    "chatter close": (0.6, ["This match could go either way.", "Nobody is running away with this one.", "Just a couple of shots between these two alliances!"]),
}


def all_lines():
    """Every line as (id, key, excitement, text)."""
    out = [(f"intro {r}", f"intro.{r}", 0.75, t) for r, t in INTRO.items()]
    for key, (heat, texts) in PER_ROBOT.items():
        out += [(f"{key} {r} {i + 1}", f"{key}.{r}", heat, t.format(r=r)) for r in ROBOTS for i, t in enumerate(texts)]
    for key, (heat, texts) in PER_ALLIANCE.items():
        for a in ("Blue", "Red"):
            # "blue" reads better than "Blue" everywhere but the start of a sentence.
            said = [t.format(a=a if t.startswith("{a}") else a.lower()) for t in texts]
            out += [(f"{key} {a} {i + 1}", f"{key}.{a}", heat, t.replace("! blue", "! Blue").replace("! red", "! Red").replace(". blue", ". Blue").replace(". red", ". Red")) for i, t in enumerate(said)]
    for key, (heat, texts) in GENERAL.items():
        out += [(f"{key} {i + 1}", key, heat, t) for i, t in enumerate(texts)]
    return out


if __name__ == "__main__":
    lines = all_lines()
    assert len({l[0] for l in lines}) == len(lines)
    print(len(lines), "lines,", sum(len(l[3].split()) for l in lines), "words")
