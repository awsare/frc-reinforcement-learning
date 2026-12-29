"""Everything the announcer can say. record.py turns this into sound clips.

A key says when a line fits, like "score.Comet" or "lead.Blue". Excitement runs from 0 (calm) to 1 (shouting).
Robots are called by team number, sometimes followed by their name: {n} is the number, {r} the name, {a} the alliance.
"""
import sys

ROBOTS = {"Comet": ("9991", "Blue"), "Badger": ("9992", "Blue"), "Glacier": ("9993", "Blue"), "Viper": ("9994", "Red"), "Rhino": ("9995", "Red"), "Ember": ("9996", "Red")}
DIGITS = ["", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine"]


def spoken(number):
    """9991 as an announcer says it: ninety-nine ninety-one."""
    return "ninety-nine ninety-" + DIGITS[int(number[3])]


PER_ROBOT = {
    "intro": (0.75, ["On the {a} alliance, team {n}, {r}!"]),
    "score": (0.6, ["{n} scores!", "{n}, {r}, scores!", "Two points for {a}, from {n}!",
        "Two more for {a}, thanks to {n}!", "{n} drops it in the upper hub!", "Right on target, {n}!", "That one's in, from {n}, {r}!", "Nicely done by {n}, {r}!",
        "{n} lines it up, and buries it!", "And {n} adds to the {a} score!", "Up, and in, for {n}!", "Good shot by team {n}!"]),
    "close": (0.6, ["{n}, right up against the hub, and in!", "From that close, {n}, {r}, will not miss!"]),
    "pressure": (0.9, ["{n} scores right through the defense!", "Even with a robot in the way, {n} gets it in!", "Pressure all around, and {n}, {r}, still scores!"]),
    "clutch": (1.0, ["{n} with a huge shot, late in the match!", "What a time to score for {n}, {r}!"]),
    "points 20": (0.8, ["That makes twenty points for {n}, {r}!", "{n} has put up twenty points already!"]),
    "points 40": (0.95, ["Forty points for {n}, {r}! Incredible!", "{n} has scored forty points in this match!"]),
    "lower": (0.5, ["One point in the lower hub, from {n}.", "{n} takes the easy point down low."]),
    "double": (0.8, ["{n} makes both! Four points for {a}!", "Two for two from {n}, {r}!", "Both shots are good for {n}!", "{n} fires twice, and both go in!", "A quick four points from {n}, {r}!", "That's a pair for team {n}!"]),
    "streak": (0.95, ["{n} cannot miss right now!", "Another one from {n}, {r}! What a run!", "{n} is heating up!", "Somebody has to slow down {n}, {r}!", "Shot after shot, {n} keeps on scoring!", "{n}, {r}, is on fire!"]),
    "long": (0.95, ["{n}, from long range, and it's good!", "What a shot from {n}, {r}!", "{n} lets it fly from way out, and it drops!", "From all the way back there, {n} scores!", "That's a long one, and {n} makes it look easy!", "From deep, it's {n}, {r}!"]),
    "defense": (0.6, ["{n}, playing strong defense.", "Great defense there by {n}, {r}."]),
    "climb.Low": (0.7, ["{n}, {r}, hangs on the low rung! Four points for {a}!"]),
    "climb.Mid": (0.75, ["{n}, {r}, hangs on the mid rung! Six points for {a}!"]),
    "climb.High": (0.9, ["{n}, {r}, reaches the high rung! Ten points for {a}!"]),
    "climb.Traversal": (1.0, ["{n}, {r}, makes the traversal rung! Fifteen points for {a}!", "All the way across! {n} earns fifteen points for {a}!"]),
}

PER_ALLIANCE = {
    "lead": (0.8, ["And {a} takes the lead!", "The {a} alliance moves in front!", "We have a new leader, and it's {a}!", "And just like that, {a} is in front!", "The lead now belongs to {a}!", "Look who's on top now, it's {a}!"]),
    "run": (0.85, ["It's all {a} right now!", "The {a} alliance is on a roll!", "{a} is piling up the points!", "Shot after shot, all of them for {a}!"]),
    "by 10": (0.5, ["{a} leads by more than ten."]),
    "by 20": (0.5, ["{a} is out in front by more than twenty."]),
    "by 30": (0.55, ["{a} is up by more than thirty points."]),
    "comeback": (0.85, ["Don't count them out, {a} is closing the gap!", "Here comes the {a} alliance, this is a game again!", "{a} is coming back, one shot at a time!", "The gap is shrinking, and {a} can feel it!"]),
    "foul points": (0.55, ["Foul. Four points for {a}.", "The referees call a foul. Four points go to {a}."]),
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
    "tied": (0.8, ["We are all tied up!", "It's a tie game, folks!", "Dead even, you couldn't draw it up any better!", "The scores are level! What a match!", "All square, with everything to play for!"]),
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

# Crescendo also uses the lines above that fit it. ShowBuilder leaves out the ones about hubs, rungs and hangars.
CRESCENDO = (
    {
        "score": (0.6, ["{n} puts it in the speaker!", "Right into the speaker, from {n}, {r}!", "The {a} speaker gets another one from {n}!", "{n}, {r}, hits the perfect note!"]),
        "loud": (0.9, ["Five points for {a}, from {n}!", "An amplified shot from {n}, {r}!", "Loud and clear! {n} makes it five!", "Amplified, and in! What a shot by {n}!"]),
        "amp": (0.5, ["{n} drops one in the amp.", "One point in the amp, from {n}, {r}."]),
        "amplify": (0.9, ["{n}, {r}, turns up the {a} speaker!", "That's two in the amp! {n} turns up the volume for {a}!"]),
        "close": (0.6, ["{n}, right up against the speaker, and in!"]),
        "climb.Chain": (0.85, ["{n}, {r}, is up on the chain! Three points for {a}!", "{n} is off the floor! That's three points for {a}!"]),
    },
    {
        "amplified": (0.85, ["The {a} speaker is amplified! Every note is worth five!", "Ten loud seconds for the {a} alliance!"]),
    },
    {
        "welcome": (0.7, ["Welcome to the finals of Crescendo!", "Six robots, two speakers, and a building full of fans. Let's play Crescendo!"]),
        "welcome solo": (0.5, ["Practice time. Just one robot, and a lot of notes to pick up."]),
        "endgame": (0.9, ["Thirty seconds left! It's time to take the stage!", "Endgame! Get to the chains!"]),
        "chatter": (0.4, [
            "Two notes in the amp, and every shot in the speaker is worth five points.",
            "Every robot can carry just one note, so every trip counts.",
            "Fresh notes keep coming out of the source, at the far end of the field.",
            "The shortest way across the field goes right under the stage.",
            "The speaker is worth two points, until somebody turns it up.",
            "It is getting crowded in front of that speaker.",
        ]),
    },
)


def all_lines(game="rapid react"):
    """Every line as (id, key, excitement, words to say, words to show). New wordings go at the end, so the ids of recorded ones stay."""
    per_robot, per_alliance, general = CRESCENDO if game == "crescendo" else (PER_ROBOT, PER_ALLIANCE, GENERAL)
    out = []
    for key, (heat, texts) in per_robot.items():
        for r, (number, a) in ROBOTS.items():
            for i, t in enumerate(texts):
                say = t.format(n=spoken(number), r=r, a=a.lower())
                show = t.replace("{n}, {r},", "{n} {r}").replace("{n}, {r}", "{n} {r}").format(n=number, r=r, a=a.lower())
                out.append((f"{key} {number} {i + 1}", f"{key}.{r}", heat, say[0].upper() + say[1:], show))
    for key, (heat, texts) in per_alliance.items():
        for a in ("Blue", "Red"):
            # "blue" reads better than "Blue" everywhere but the start of a sentence.
            said = [t.format(a=a if t.startswith("{a}") else a.lower()) for t in texts]
            for i, t in enumerate(said):
                t = t.replace("! blue", "! Blue").replace("! red", "! Red").replace(". blue", ". Blue").replace(". red", ". Red")
                out.append((f"{key} {a} {i + 1}", f"{key}.{a}", heat, t, t))
    for key, (heat, texts) in general.items():
        out += [(f"{key} {i + 1}", key, heat, t, t) for i, t in enumerate(texts)]
    return out


if __name__ == "__main__":
    # With a file name, also writes the list that check.ps1 reads: python lines.py crescendo lines.tsv
    for game in ("rapid react", "crescendo"):
        lines = all_lines(game)
        assert len({l[0] for l in lines}) == len(lines)
        print(f"{game}: {len(lines)} lines, {sum(len(l[3].split()) for l in lines)} words")
        if len(sys.argv) > 2 and sys.argv[1] == game:
            open(sys.argv[2], "w", encoding="utf-8").writelines(f"{l[0]}\t{l[3]}\n" for l in lines)
