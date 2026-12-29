using UnityEngine;
using C = FrcRl.CrescendoSpec;

namespace FrcRl
{
    /// <summary>
    /// The scripted robot for Crescendo. It fetches the nearest note it may take, from the floor or its source, and brings
    /// it to the speaker, or to the amp when that will pay off for the whole alliance. It leaves in time to climb a chain.
    /// </summary>
    [DefaultExecutionOrder(-5)]
    public class CrescendoDriver : ScriptedDriver
    {
        // Distances to the speaker, measured on the floor from below its opening.
        const float RangeNear = 1.4f, RangeFar = 3.3f, RangePlanted = 4.0f, StandNear = 1.9f, StandFar = 2.8f;
        const float WidestAngle = 50f;      // from straight in front of the speaker, in degrees
        const float ShootTime = 0.9f, AmpTime = 1.2f, SourceTime = 0.8f;
        const float LineUpTime = 2f, ClimbMargin = 2f;
        const float Traffic = 1.25f;        // how much longer the way to the stage takes when everybody is on it
        const float Rush = 16f;             // when most robots climb. The way home is around the other stage then, not under it
        const float Lane = 2.2f;            // from the middle of the field, for robots on their way across it
        const float DetourWithPartners = 3.5f, DetourAlone = 1f; // seconds the way to the amp may cost

        bool atSource;
        int chain = -1;       // the one this robot is going to climb
        bool swapped;
        float backOutUntil, alignedSince;
        Vector3 wants, stuckAt, cameBy, clear;
        float stuckSince, roomUntil, noRoomUntil, wedgedUntil, detourUntil;
        NavGrid detour;

        /// <summary>True while this robot is taking its note to the amp.</summary>
        public bool GoesToAmp { get; private set; }

        /// <summary>How long this robot has been trying to drive without getting anywhere.</summary>
        float StuckFor => Now - stuckSince;

        // Nobody calls fouls here, so there is no place to stay away from.
        protected override NavGrid Map => Now < detourUntil ? detour : AroundClimbers;
        NavGrid AroundClimbers => field.MapAroundClimbers(robot, TimeLeft < Rush);
        protected override bool IsProtected(Robot other) => other.Climber.OffFloor;
        /// <summary>A robot on a chain hangs low enough to run into.</summary>
        protected override bool IsInTheWay(Robot other) => true;

        protected override void Forget()
        {
            base.Forget();
            GoesToAmp = atSource = swapped = false;
            chain = -1;
            backOutUntil = roomUntil = noRoomUntil = wedgedUntil = detourUntil = 0f;
            stuckSince = Now;
        }

        protected override RobotCommand Decide()
        {
            if (!field.Match.RobotsEnabled) return default;
            if (climber.OffFloor)
            {
                Activity = "hanging";
                return default;
            }
            if (climber.State == ClimbState.Idle && (Now < wedgedUntil || Now >= noRoomUntil && IsInTheWayOfSomebody()))
            {
                if (Now >= wedgedUntil && StuckFor > 1.5f) noRoomUntil = Now + 2f; // it cannot get away, so it goes on as before
                Activity = "making room";
                return Unstick(new RobotCommand { velocity = Flat(clear * 3f) });
            }
            if (IsPinning()) return BackOff();
            bool loaded = robot.Held.Count > 0;
            RobotCommand command = ShouldClimb(loaded) ? Climb() : loaded ? Deliver() : Role == BotRole.Defender ? Defend() : Collect();
            if (Activity != "shooting") planted = false;
            return Unstick(command);
        }

        // ---- Crossing the field ----

        /// <summary>
        /// Every way between a source and a speaker leads through the middle, so robots would keep meeting head-on there.
        /// On the way to the other end they keep right instead, and drive straight on once they are past the middle.
        /// </summary>
        bool IsCrossing(Vector3 goal, out Vector3 lane)
        {
            float x = Here.x, way = Mathf.Sign(goal.x - x);
            lane = new Vector3(0f, 0f, -way * Lane);
            return x * way < -1.2f && goal.x * way > 1.2f;
        }

        RobotCommand Travel(Vector3 goal, Vector3 face, float arriveSpeed = 0f) =>
            IsCrossing(goal, out Vector3 lane) ? Drive(lane, Vector3.zero, robot.Spec.maxSpeed) : Drive(goal, face, arriveSpeed);

        // ---- Notes ----

        RobotCommand Collect()
        {
            GoesToAmp = false;
            Cargo best = null;
            float bestCost = float.MaxValue;
            foreach (Cargo c in field.Cargo)
            {
                if (c.State != CargoState.Free || !c.MayTake(robot.Alliance) || Ignores(c)) continue;
                Vector3 p = field.transform.InverseTransformPoint(c.Body.position);
                if (p.y > 0.5f) continue; // still in the air
                float way = Map.Distance(Here, p), cost = way - (c == target ? 0.6f : 0f);
                if (cost >= bestCost || PartnerIsCloser(c, p, way)) continue;
                bestCost = cost;
                best = c;
            }

            // The source is one more place with notes, for as many robots as it has notes.
            Vector3 spot = C.Source(robot.Alliance) + C.SourceOut(robot.Alliance) * (robot.Spec.HalfWidthWithBumpers + 0.2f);
            int others = 0;
            foreach (Robot r in field.Robots) if (r != robot && r.Driver is CrescendoDriver d && d.enabled && r.Alliance == robot.Alliance && d.atSource) others++;
            float toSource = Map.Distance(Here, spot) + SourceTime * CruiseSpeed - (atSource ? 0.6f : 0f);
            atSource = best == null || field.Speakers.Stock(robot.Alliance) > others && toSource < bestCost;
            if (!atSource) { SetTarget(best); return Fetch(best); }

            SetTarget(null);
            Activity = "going to the source";
            // A note that slides out in front of the robot is an ordinary loose note, and the nearest one.
            Vector3 toWall = -C.SourceOut(robot.Alliance);
            float distance = Vector3.ProjectOnPlane(spot - Here, Vector3.up).magnitude;
            RobotCommand command = Travel(spot, distance < 2.5f ? toWall : Vector3.zero, distance < 1.2f ? 0f : 1f);
            command.intake = distance < 2f;
            return command;
        }

        /// <summary>
        /// Like Chase, but some notes lie against a leg of a stage or behind one. Those have to be taken from an open side.
        /// </summary>
        RobotCommand Fetch(Cargo c)
        {
            float half = robot.Spec.HalfWidthWithBumpers;
            Vector3 note = field.transform.InverseTransformPoint(c.Body.position), here = Here;
            note.y = here.y = 0f;
            Vector3 way = note - here;
            if (IsCrossing(note, out Vector3 lane))
            {
                Activity = "collecting";
                return Drive(lane, Vector3.zero, robot.Spec.maxSpeed);
            }
            if (way.magnitude < half + 0.15f || Map.IsClear(here, note - way.normalized * (half + 0.1f))) return Chase(c);

            float reach = half + robot.Spec.intakeReach - 0.08f, bestCost = float.MaxValue;
            Vector3 stand = here, face = way;
            for (int angle = 0; angle < 360; angle += 15)
            {
                Vector3 d = FieldSpec.Direction(angle), spot = note - d * reach;
                if (Mathf.Abs(spot.x) > FieldSpec.HalfLength || Mathf.Abs(spot.z) > FieldSpec.HalfWidth || !Map.IsFree(spot)) continue;
                float cost = Map.Distance(here, spot);
                if (cost >= bestCost) continue;
                bestCost = cost;
                (stand, face) = (spot, d);
            }
            if (bestCost == float.MaxValue) return Chase(c);
            Activity = "collecting";
            float left = (stand - here).magnitude, off = Vector3.Angle(robot.Body.rotation * Vector3.forward, face);
            RobotCommand command = Drive(stand, left < 2f ? face : Vector3.zero, left < 0.5f ? 0.3f : 1f);
            command.intake = left < 0.6f && off < 45f;
            return command;
        }

        RobotCommand Deliver()
        {
            atSource = false;
            SetTarget(null);
            GoesToAmp = WantsAmp();
            return GoesToAmp ? Toss() : Shoot();
        }

        static Vector3 Below(Alliance side) => C.Point(side, C.HoodReach * 0.5f, 0f, C.SpeakerZ);

        /// <summary>Nearest good place to shoot from.</summary>
        Vector3 ShootingSpot(Vector3 from)
        {
            Vector3 speaker = Below(robot.Alliance), way = from - speaker;
            float angle = Mathf.Atan2(way.z, way.x * C.Out(robot.Alliance)) * Mathf.Rad2Deg;
            angle = Mathf.Clamp(angle, -WidestAngle, WidestAngle);
            Vector3 d = FieldSpec.Direction(angle);
            d.x *= C.Out(robot.Alliance);
            return speaker + d * Mathf.Clamp(new Vector2(way.x, way.z).magnitude, StandNear, StandFar);
        }

        Vector3 AmpSpot => C.Point(robot.Alliance, C.AmpFromWall, 0f, FieldSpec.HalfWidth - robot.Spec.HalfWidthWithBumpers - 0.04f);

        /// <summary>
        /// Two notes in the amp more than double what the speaker is worth for a while. That pays if there are partners to
        /// make use of it. No more robots go than it takes.
        /// </summary>
        bool WantsAmp()
        {
            if (field.Speakers.IsLoud(robot.Alliance)) return false;
            int coming = field.Speakers.AmplifierOf(robot.Alliance).banked, scorers = 1;
            foreach (Robot r in field.Robots)
            {
                if (r == robot || r.Alliance != robot.Alliance || r.Climber.OffFloor || r.Driver && r.Driver.enabled && r.Driver.Role == BotRole.Defender) continue;
                scorers++;
                if (r.Held.Count > 0 && r.Driver is CrescendoDriver d && d.enabled && d.GoesToAmp) coming++;
            }
            if (coming >= C.NotesToAmplify) return false;
            if (TimeLeft < 12f) return false; // too late to use it
            float detour = DriveTime(Here, AmpSpot) + AmpTime - DriveTime(Here, ShootingSpot(Here)) - ShootTime;
            return detour < (scorers > 1 ? DetourWithPartners : DetourAlone) + (GoesToAmp ? 1f : 0f);
        }

        RobotCommand Shoot()
        {
            Activity = "shooting";
            Vector3 way = Here - Below(robot.Alliance);
            float distance = new Vector2(way.x, way.z).magnitude, angle = Mathf.Abs(Mathf.Atan2(way.z, way.x * C.Out(robot.Alliance)) * Mathf.Rad2Deg);
            planted = distance > RangeNear && distance < (planted ? RangePlanted : RangeFar) && angle < WidestAngle + 5f;
            if (planted) return TakeAim(3.5f);
            return Travel(ShootingSpot(Here), distance < 5f ? -way : Vector3.zero, 1.2f); // it stops when it gets into range, so there is no need to slow down
        }

        RobotCommand Toss()
        {
            Activity = "going to the amp";
            Vector3 way = AmpSpot - Here;
            way.y = 0f;
            if (way.magnitude > 0.9f) return Travel(AmpSpot, way.magnitude < 2.5f ? Vector3.forward : Vector3.zero, 1f);
            RobotCommand command = new RobotCommand { velocity = Vector2.ClampMagnitude(Flat(way * 5f), 2f), yawRate = TurnTo(Vector3.forward) };
            float off = Vector3.Angle(robot.Body.rotation * Vector3.forward, field.transform.forward);
            if (Mathf.Abs(way.x) < 0.15f && way.z < 0.15f && off < 8f && robot.Body.linearVelocity.magnitude < 0.6f) command.shooter = ShooterAction.ShootLower;
            return command;
        }

        // ---- Climbing ----

        ChainStage Stage => (ChainStage)climber.Site;

        /// <summary>Where to line up for a chain: outside it, so that partners do not cross each other under the stage.</summary>
        Vector3 Outside(int lane) => Stage.Middle + Stage.Way(lane) * 1.9f;

        /// <summary>
        /// Leads around the stage to the outside of a chain, not under it, where partners may hang already. Gives the next
        /// place to drive to and about how far it is in all.
        /// </summary>
        Vector3 WayAround(Vector3 from, int lane, out float distance)
        {
            const float radius = 2.5f;
            Vector3 out1 = from - Stage.Middle, out2 = Stage.Way(lane);
            float away = new Vector2(out1.x, out1.z).magnitude, angle = Mathf.Atan2(out1.z, out1.x) * Mathf.Rad2Deg;
            float turn = Mathf.DeltaAngle(angle, Mathf.Atan2(out2.z, out2.x) * Mathf.Rad2Deg);
            float straight = Mathf.Max(35f, Mathf.Acos(Mathf.Min(1f, radius / Mathf.Max(away, radius))) * Mathf.Rad2Deg); // reached in a straight line
            if (Mathf.Abs(turn) <= straight)
            {
                distance = Map.Distance(from, Outside(lane));
                return Outside(lane);
            }
            Vector3 next = Stage.Middle + FieldSpec.Direction(angle + Mathf.Sign(turn) * straight) * radius;
            distance = Map.Distance(from, next) + (Mathf.Abs(turn) - straight) * Mathf.Deg2Rad * radius;
            return next;
        }

        /// <summary>The nearest chain that nobody has and no partner is on the way to. Once chosen, it stays the one.</summary>
        int PickChain(Vector3 from)
        {
            if (chain >= 0 && Stage.IsFree(chain, Rung.Chain, robot)) return chain;
            chain = -1;
            float nearest = float.MaxValue;
            for (int lane = 0; lane < Stage.Lanes; lane++)
            {
                if (!Stage.IsFree(lane, Rung.Chain, robot)) continue;
                bool planned = false;
                foreach (Robot r in field.Robots)
                    planned |= r != robot && r.Alliance == robot.Alliance && r.Driver is CrescendoDriver d && d.enabled && d.hanging && d.chain == lane;
                WayAround(from, lane, out float distance);
                if (planned || distance >= nearest) continue;
                nearest = distance;
                chain = lane;
            }
            return chain;
        }

        /// <summary>Two partners on their way to chains exchange them if that is shorter, so that they do not have to pass each other.</summary>
        void SwapChains()
        {
            if (climber.State != ClimbState.Idle || swapped) return; // once is enough, or they might go back and forth
            foreach (Robot r in field.Robots)
            {
                if (r == robot || r.Alliance != robot.Alliance || r.Climber.State != ClimbState.Idle || !(r.Driver is CrescendoDriver d) || !d.enabled || !d.hanging || d.chain < 0) continue;
                WayAround(Here, chain, out float mine);
                WayAround(Local(r), d.chain, out float its);
                WayAround(Here, d.chain, out float mineThen);
                WayAround(Local(r), chain, out float itsThen);
                if (mineThen + itsThen > mine + its - 1f) continue;
                (chain, d.chain) = (d.chain, chain);
                swapped = d.swapped = true;
                return;
            }
        }

        /// <summary>True once there would be no time left to climb after delivering the note the robot has, if any.</summary>
        bool ShouldClimb(bool loaded)
        {
            if (!field.Match.IsEndgame) return hanging = false;
            if (!hanging) chain = -1; // a nearer one may have come up
            Vector3 from = loaded && !hanging ? ShootingSpot(Here) : Here;
            if (PickChain(from) < 0) return hanging = false;
            if (hanging) return true;
            float busy = loaded ? DriveTime(Here, from) + ShootTime : 0f;
            WayAround(from, chain, out float distance);
            float needed = distance / CruiseSpeed * Traffic + LineUpTime + robot.Spec.chainTime + ClimbMargin;
            return hanging = TimeLeft - busy < needed + (loaded ? 0f : 3f); // without a note, there has to be time for more than the way
        }

        RobotCommand Climb()
        {
            Activity = "going to climb";
            GoesToAmp = atSource = false;
            SetTarget(null);
            SwapChains();
            RobotCommand up = new RobotCommand { climb = ClimbCommand.Up };
            Vector3 way = Stage.Way(chain), next = WayAround(Here, chain, out _);
            if (climber.State == ClimbState.Aligning)
            {
                if (Now - alignedSince < 4f) return up;
                backOutUntil = Now + 1f; // somebody is in the way, so try again from outside
            }
            alignedSince = Now;
            Vector3 from = Here - Stage.Middle;
            bool isOutside = Vector3.Dot(from, way) > 0.7f && Mathf.Abs(Vector3.Dot(from, Vector3.Cross(Vector3.up, way))) < 0.7f;
            if (isOutside && Now >= backOutUntil && climber.CanClimb(ClimbCommand.Up)) return up;
            bool there = next == Outside(chain);
            return Travel(next, there ? -way : Vector3.zero, there ? 1.5f : 3.5f);
        }

        // ---- Giving way ----

        /// <summary>Robots stand still to aim or line up, which paths do not know about. After a second of pushing against
        /// some, the path leads around them. If that does not help, it is wedged in and backs out the way it came.</summary>
        RobotCommand Unstick(RobotCommand command)
        {
            const float Around = 0.95f;
            wants = new Vector3(command.velocity.x, 0f, command.velocity.y);
            if (wants.magnitude < 1f || command.climb != ClimbCommand.None || mark && robot.Touching.Contains(mark) || Vector3.Distance(Here, stuckAt) > 0.3f)
            {
                stuckAt = Here;
                stuckSince = Now;
                cameBy = wants.normalized;
            }
            else if (StuckFor > 2f && Now > wedgedUntil + 1f && robot.Touching.Count > 0)
            {
                clear = -cameBy;
                wedgedUntil = Now + 1f;
            }
            else if (StuckFor > 1f && Now >= detourUntil && robot.Touching.Count > 0)
            {
                detour = new NavGrid(AroundClimbers, p =>
                {
                    foreach (Robot r in robot.Touching) if (Vector3.ProjectOnPlane(Local(r) - p, Vector3.up).magnitude < Around) return true;
                    return false;
                });
                detourUntil = Now + 2.5f;
            }
            return AvoidGettingStuck(command);
        }

        /// <summary>
        /// True if this robot stands where somebody is lining up for a chain, or where a partner cannot get past. They would
        /// push against each other for good. Sets the direction that clears the place best.
        /// </summary>
        bool IsInTheWayOfSomebody()
        {
            foreach (Robot r in field.Robots)
            {
                if (r == robot) continue;
                if (r.Climber.State == ClimbState.Aligning && IsUnder((ChainStage)r.Climber.Site))
                {
                    roomUntil = Now + 0.4f;
                    return true;
                }
                Vector3 start = Local(r), way;
                bool stuck = false;
                if (r.Climber.State == ClimbState.Aligning && (Role != BotRole.Defender || r.Alliance == robot.Alliance)) way = r.Climber.Site.Grip(r.Climber.Lane, Rung.Chain) - start;
                // Whoever has been stuck for longer goes first.
                else if (r.Alliance == robot.Alliance && r.Driver is CrescendoDriver d && d.enabled && d.StuckFor > Mathf.Max(1f, StuckFor) && robot.Touching.Contains(r)) (way, stuck) = (d.wants.normalized * 0.8f, true);
                else continue;
                if (!IsBetween(start, way, stuck)) continue;
                roomUntil = Mathf.Max(roomUntil, Now + 0.4f);
                return true;
            }
            return Now < roomUntil;
        }

        /// <summary>
        /// True if this robot is under a stage that somebody is about to climb. It would soon be shut in there, so it has to
        /// leave through a chain that is still free. Sets the direction to the nearest one.
        /// </summary>
        bool IsUnder(ChainStage stage)
        {
            Vector3 out1 = Here - stage.Middle;
            if (!stage.Contains(Here, 1.5f - C.StageRadius)) return false;
            int exit = -1;
            for (int lane = 0; lane < stage.Lanes; lane++)
                if (stage.IsFree(lane, Rung.Chain, robot) && (exit < 0 || Vector3.Dot(stage.Way(lane), out1) > Vector3.Dot(stage.Way(exit), out1))) exit = lane;
            if (exit < 0) return false;
            Vector3 here = Here;
            here.y = 0f;
            clear = (field.Map.Next(here, stage.Middle + stage.Way(exit) * 2.8f) - here).normalized;
            return true;
        }

        /// <summary>True if this robot stands on the way of another one, and sets how to clear it. One that is stuck against
        /// this robot needs room on every side.</summary>
        bool IsBetween(Vector3 start, Vector3 way, bool stuck)
        {
            const float Room = 1.1f; // metres between the middles of the two robots
            Vector3 here = Here;
            start.y = way.y = here.y = 0f;
            bool behind = way.magnitude > 0.3f && Vector3.Dot(here - start, way) < 0f;
            if (behind && stuck) way = Vector3.zero;
            float Off(Vector3 p) => Vector3.Distance(p, start + way * Mathf.Clamp01(Vector3.Dot(p - start, way) / Mathf.Max(way.sqrMagnitude, 1e-4f)));
            float now = Off(here), best = now + 0.15f;
            if (!stuck && (behind || now > Room)) return false;
            clear = (here - start - way * 0.5f).normalized; // if there is no way out, at least pull away
            Vector3 stage = field.SiteFor(Opponent).Middle; // no place to hide: robots come in from every side
            float toStage = Vector3.Distance(here, stage);
            for (int angle = 0; angle < 360; angle += 15)
            {
                Vector3 d = FieldSpec.Direction(angle), to = here + d * 0.8f;
                float off = Off(to);
                if (off <= best || Off(here + d * 0.3f) < now - 0.05f || !field.Map.IsClear(here, to)) continue;
                if (toStage < C.StageRadius + 1f && Vector3.Distance(to, stage) < toStage) continue;
                best = off;
                clear = d;
            }
            return true;
        }

        // ---- Defending ----

        RobotCommand Defend()
        {
            PickMark();
            if (!mark)
            {
                Activity = "guarding";
                return Drive(C.Point(Opponent, 5f, 0f, C.SpeakerZ), Vector3.zero);
            }
            Activity = "defending";
            Vector3 at = Local(mark) + mark.Body.linearVelocity * 0.2f, toSpeaker = Below(Opponent) - at, toMark = at - Here;
            at.y = toSpeaker.y = toMark.y = 0f;
            toSpeaker.Normalize();
            bool between = Vector3.Dot(-toMark.normalized, toSpeaker) > 0.3f;
            if (toMark.magnitude < 1.7f && between)
                return new RobotCommand { velocity = Flat(toMark.normalized * robot.Spec.maxSpeed), yawRate = TurnTo(toMark) };
            return Drive(at + toSpeaker * 1.1f, toMark, 2f, mark);
        }
    }
}
