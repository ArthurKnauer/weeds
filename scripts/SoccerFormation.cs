using System;
using Godot;

namespace Meadow;

/// <summary>
/// A field player's place in its team's 4-4-2 (docs/soccer.md, task 2), held for good in
/// <see cref="MobStore.Role"/>: the index into <see cref="SoccerFormation.Spots"/>. Left and right as
/// seen facing the goal the team attacks. The player's slot from task 5 on is <see cref="LeftCentreMid"/>.
/// </summary>
public enum SoccerRole : byte
{
    LeftBack,
    LeftCentreBack,
    RightCentreBack,
    RightBack,
    LeftMid,
    /// <summary>The left central midfielder: the slot the player takes in its team (task 5).</summary>
    LeftCentreMid,
    RightCentreMid,
    RightMid,
    LeftForward,
    RightForward,
}

/// <summary>The three lines of a formation; each keeps to its band along the pitch (<see cref="SoccerSettings.Band"/>).</summary>
public enum SoccerLine : byte { Defence, Midfield, Attack }

/// <summary>
/// Whether a team has the ball (<see cref="SoccerPossession"/>): it pushes up with it
/// (<see cref="SoccerSettings.PushUpMeters"/>) and drops back without it (<see cref="SoccerSettings.DropBackMeters"/>).
/// </summary>
public enum SoccerStance : sbyte { Defending = -1, Loose = 0, Attacking = 1 }

/// <summary>
/// Tunables of the teams' play (<see cref="SoccerTeams"/>, <see cref="SoccerFormation"/>; the F7 panel's
/// Soccer tab). Out-of-range values are tolerated: negative distances, speeds and times count as
/// 0, a band given backwards is read the right way round and kept within the pitch (0 … 1).
/// </summary>
public sealed class SoccerSettings
{
    /// <summary>
    /// A home spot follows the ball by these shares of its offset from the pitch's middle: along the pitch,
    /// across it, and across for the wide players (the full-backs and wide mids), who keep the width.
    /// </summary>
    public float BallShiftAlong { get; set; } = 0.55f;
    public float BallShiftAcross { get; set; } = 0.3f;
    public float WideShiftAcross { get; set; } = 0.15f;
    /// <summary>The whole team moves this far (m) toward the goal it attacks while it has the ball, and back without it.</summary>
    public float PushUpMeters { get; set; } = 10f;
    public float DropBackMeters { get; set; } = 5f;
    /// <summary>
    /// Each line's band along the pitch (shares of the way from the own goal line, 0, to the line of the goal
    /// attacked, 1): a home spot stays in its line's band.
    /// </summary>
    public float DefenceFrom { get; set; } = 0f;
    public float DefenceTo { get; set; } = 0.45f;
    public float MidfieldFrom { get; set; } = 0.25f;
    public float MidfieldTo { get; set; } = 0.75f;
    public float AttackFrom { get; set; } = 0.5f;
    public float AttackTo { get; set; } = 1f;
    /// <summary>Home spots stay this far (m) inside the touch and goal lines.</summary>
    public float FieldMarginMeters { get; set; } = 3f;

    /// <summary>
    /// Going to its spot: a jog, a run when farther than <see cref="FarMeters"/> (it then faces where it runs;
    /// nearer it faces the ball and steps sideways or backwards). It slows within <see cref="SlowMeters"/>,
    /// stops within <see cref="StopMeters"/> and starts again only beyond <see cref="StartMeters"/> (the dead
    /// zone: nobody jitters on its spot). Its heading turns at <see cref="TurnRateDegrees"/> (°/s).
    /// </summary>
    public float JogSpeed { get; set; } = 3.5f;
    public float RunSpeed { get; set; } = 7f;
    /// <summary>The human runs (and dribbles) this many times as fast as the NPCs (the user's call, 2026-11-05).</summary>
    public float PlayerSpeedFactor { get; set; } = 1.5f;
    public float FarMeters { get; set; } = 8f;
    public float SlowMeters { get; set; } = 3f;
    public float StopMeters { get; set; } = 1f;
    public float StartMeters { get; set; } = 2f;
    public float TurnRateDegrees { get; set; } = 360f;
    /// <summary>Team-mates closer than <see cref="SeparationMeters"/> push off each other, at up to <see cref="SeparationSpeed"/> (m/s) on top of their step.</summary>
    public float SeparationMeters { get; set; } = 2.5f;
    public float SeparationSpeed { get; set; } = 1.5f;

    /// <summary>
    /// The chaser (one per team, the one that reaches the ball first) changes only for one sooner by both this
    /// share of its time and these metres at the run (<see cref="MobKindSettings.KickRunSpeed"/>): the hysteresis.
    /// </summary>
    public float ChaserShare { get; set; } = 0.2f;
    public float ChaserMeters { get; set; } = 2f;
    /// <summary>
    /// Defending, the second fastest to the ball closes in on it when within <see cref="PressureReach"/> m, to a
    /// spot <see cref="PressureGap"/> m off it on the side of the own goal.
    /// </summary>
    public bool Pressure { get; set; } = true;
    public float PressureReach { get; set; } = 20f;
    public float PressureGap { get; set; } = 2f;

    /// <summary>
    /// Dribbling (<see cref="SoccerDribble"/>): an NPC dribbler runs at <see cref="DribbleSpeed"/> (m/s, a little slower
    /// than the free run, times its pace), turning its run at up to <see cref="DribbleTurnDegrees"/> (°/s). It controls a ball (the chaser becomes the
    /// dribbler, a kick reaches it) whose centre is within <see cref="ControlReach"/> (m) of its feet, low and done
    /// bouncing (<see cref="SoccerDribble.Settled"/>), in front, no faster against it than <see cref="ControlSpeed"/> (m/s); it loses it beyond <see cref="LoseMeters"/>, in the
    /// air (its bottom above <see cref="DribbleHeight"/> m), or touched by someone else, and then can't take it again
    /// for <see cref="RegainSeconds"/>.
    /// </summary>
    public float DribbleSpeed { get; set; } = 5.5f;
    public float DribbleTurnDegrees { get; set; } = 120f;
    public float ControlReach { get; set; } = 3f;
    public float ControlSpeed { get; set; } = 20f;
    public float LoseMeters { get; set; } = 4f;
    public float DribbleHeight { get; set; } = 1f;
    public float RegainSeconds { get; set; } = 0.8f;
    /// <summary>
    /// A ball counts as done bouncing (<see cref="SoccerDribble.Settled"/>) moving up or down slower than this share of
    /// √(g · <see cref="DribbleHeight"/>); 1 keeps even a full bounce below half the dribble height.
    /// </summary>
    public float SettleShare { get; set; } = 1f;
    /// <summary>
    /// The dribble's spring (<see cref="SoccerDribble.Assist"/>) pulls the ball toward the point <see cref="DribbleAhead"/> (m)
    /// in front of the dribbler's feet (the ball's centre there) with <see cref="AssistStiffness"/> (1/s²) and matches the
    /// dribbler's velocity with <see cref="AssistDamping"/> (1/s; 2√stiffness is critically damped), capped at
    /// <see cref="AssistShare"/> × g × the ball's mass, only while the ball is on the ground (or lifted with a jumping dribbler's feet) and within
    /// <see cref="AssistReach"/> (m). A kick or slide meeting the ball, a team-mate's or goalie's body touching it, or an
    /// opponent's feet nearer to it than the dribbler's (<see cref="SoccerDribble.Stealer"/>) end the dribble, and the spring with it.
    /// </summary>
    public float DribbleAhead { get; set; } = 1f;
    public float AssistStiffness { get; set; } = 300f;
    public float AssistDamping { get; set; } = 35f;
    public float AssistShare { get; set; } = 30f;
    public float AssistReach { get; set; } = 4f;
    /// <summary>
    /// In a jump (<see cref="SoccerHeader.Jumping"/>) the spring pulls the ball to <see cref="AirDribbleAhead"/> (m) in front of
    /// the feet instead, with <see cref="AirAssistStiffness"/> (1/s²; the damping scaled by √(its ratio to
    /// <see cref="AssistStiffness"/>), so it stays as damped). 1.1 m keeps the ball (radius 0.6 m) clear of a figure's body
    /// (radius 0.45 m) through take-off and landing. The ball also rises and falls with the feet (<see cref="SoccerDribble.LiftSpeed"/>),
    /// so it passes over a slide (<see cref="SoccerDribble.Hopped"/>) and is far from an opponent's feet on the ground
    /// (<see cref="SoccerDribble.Stealer"/>).
    /// </summary>
    public float AirDribbleAhead { get; set; } = 1.1f;
    public float AirAssistStiffness { get; set; } = 160f;
    /// <summary>
    /// The dribbler steers toward the goal it attacks: of <see cref="DribbleHeadings"/> headings within
    /// ±<see cref="DribbleSpreadDegrees"/> of it, the one with the most room from opponents within
    /// <see cref="DribbleLookMeters"/> ahead, its room jittered by up to <see cref="DribbleNoise"/> of that look.
    /// </summary>
    public int DribbleHeadings { get; set; } = 7;
    public float DribbleSpreadDegrees { get; set; } = 60f;
    public float DribbleLookMeters { get; set; } = 12f;
    public float DribbleNoise { get; set; } = 0.25f;

    /// <summary>
    /// Decisions (<see cref="SoccerPlay.Decide"/>): the dribbler weighs shooting, passing and dribbling on every
    /// <see cref="DecideSeconds"/>, the first time <see cref="ReactionSeconds"/> (± a third) after it took the ball.
    /// It shoots within <see cref="ShootRange"/> (m) of the goal attacked when at least <see cref="ShootOpenShare"/> of
    /// the points sampled across the mouth are open (a chip over a goalie more than <see cref="ChipDepth"/> m off its
    /// line), and passes to a team-mate <see cref="PassMinMeters"/> … <see cref="PassMaxMeters"/> away when the pass
    /// scores above dribbling on: <see cref="PassForwardWeight"/> per 30 m it gets the ball forward,
    /// <see cref="PassLowBonus"/> for a low pass (open line), less <see cref="PassDistanceWeight"/> at the farthest;
    /// never to one with an opponent within <see cref="MarkedMeters"/> of where the ball arrives. Dribbling on scores
    /// <see cref="DribbleScore"/>, less <see cref="PressurePenalty"/> under pressure (an opponent within
    /// <see cref="PressureMeters"/> in front).
    /// </summary>
    public float DecideSeconds { get; set; } = 0.25f;
    public float ReactionSeconds { get; set; } = 0.3f;
    public float ShootRange { get; set; } = 25f;
    /// <summary>
    /// Late aim (<see cref="SoccerPlay.LateAim"/>): an NPC's shot re-picks its point across the mouth at the contact, against
    /// where the goalie is then and where it is heading, instead of keeping the aim chosen when the wind-up began. Off: the old aim.
    /// </summary>
    public bool LateAim { get; set; } = true;
    public float ShootOpenShare { get; set; } = 0.25f;
    public float ChipDepth { get; set; } = 4f;
    public float PassMinMeters { get; set; } = 6f;
    public float PassMaxMeters { get; set; } = 40f;
    public float PassForwardWeight { get; set; } = 1f;
    public float PassLowBonus { get; set; } = 0.15f;
    public float PassDistanceWeight { get; set; } = 0.3f;
    public float MarkedMeters { get; set; } = 3f;
    public float DribbleScore { get; set; } = 0.35f;
    public float PressureMeters { get; set; } = 3f;
    public float PressurePenalty { get; set; } = 0.6f;

    /// <summary>
    /// The kick on the run (<see cref="SoccerKick"/>): it may strike when the ball is within reach and the target within
    /// ±<see cref="ConeDegrees"/> of its facing. Its strength (0 … 1) gives the ball <see cref="MinKickSpeed"/> …
    /// <see cref="MaxKickSpeed"/> (m/s) and takes a wind-up of strength × <see cref="ChargeSeconds"/> (the arms rising),
    /// then the leg swings for <see cref="SwingSeconds"/>. A low kick leaves at <see cref="LowKickDegrees"/> up, fast
    /// enough to arrive with <see cref="PassArriveSpeed"/> left; a lob flies <see cref="LobBaseSeconds"/> plus
    /// <see cref="LobSecondsPerMetre"/> a metre; a shot goes low at <see cref="ShotStrength"/>. A goalie's clearance
    /// with nobody free to pass to is a lob <see cref="ClearanceMeters"/> upfield. At the leg's contact the ball counts
    /// as met within <see cref="KickReach"/> (m) of the feet, more than the reach a kick is planned in, so a ball a
    /// dribble's turn swung out still meets the foot.
    /// </summary>
    public float ConeDegrees { get; set; } = 45f;
    /// <summary>Halved from 1 s (the user's call, 2026-11-05).</summary>
    public float ChargeSeconds { get; set; } = 0.5f;
    public float KickReach { get; set; } = 2.8f;
    public float MinKickSpeed { get; set; } = 5f;
    /// <summary>
    /// Raised from 24 (task 12): a full charge flies about 3/4 of the 105 m field (about 80 m at the best loft, drag
    /// included, pinned by a unit test).
    /// </summary>
    public float MaxKickSpeed { get; set; } = 30f;
    /// <summary>
    /// The human's shortest charged kick (the hold's end of the tap, <see cref="TapPassSeconds"/>, released at once; task
    /// 12): hard enough to score from about 25 m. It grows to <see cref="MaxKickSpeed"/> at <see cref="ChargeSeconds"/>
    /// (<see cref="SoccerPlay.ChargedSpeed"/>); NPCs and the tap's weakest kick use <see cref="MinKickSpeed"/> …
    /// <see cref="MaxKickSpeed"/>.
    /// </summary>
    public float QuickKickSpeed { get; set; } = 22f;
    /// <summary>The human's charged kick leaves this many degrees above the view's pitch (PlayerSoccer), kept within 0 … 50°.</summary>
    public float LoftAboveViewDegrees { get; set; } = 10f;
    /// <summary>Human assisted shots: uniform error within ± this angle on each goal-plane axis,
    /// sampled once on release. Three times the original angle, about ±3 m from halfway on a 105 m pitch.</summary>
    public float HumanShotErrorDegrees { get; set; } = 3f * 1.0912162f;
    public float SwingSeconds { get; set; } = 0.5f;
    public float LowKickDegrees { get; set; } = 3f;
    public float PassArriveSpeed { get; set; } = 4f;
    public float LobBaseSeconds { get; set; } = 0.5f;
    public float LobSecondsPerMetre { get; set; } = 0.06f;
    public float ShotStrength { get; set; } = 0.9f;
    public float ClearanceMeters { get; set; } = 45f;
    /// <summary>
    /// The goalie's catch (<see cref="MobGoalie.CatchChance"/>, docs/soccer-polish.md task 4): a ball reaching its hands
    /// in its zone slower than <see cref="KeeperCatchSure"/> (m/s) is caught, a faster one less often, none from
    /// <see cref="KeeperCatchMax"/> on (hard shots beat it). It holds the ball <see cref="KeeperHoldSeconds"/> (s) while its
    /// team moves up, then punts it <see cref="ClearanceMeters"/> upfield.
    /// </summary>
    public float KeeperCatchSure { get; set; } = 8f;
    public float KeeperCatchMax { get; set; } = 16f;
    public float KeeperHoldSeconds { get; set; } = 1.5f;
    /// <summary>
    /// The human's tap (<see cref="SoccerHuman"/>): LMB let go within <see cref="TapPassSeconds"/> passes to the team-mate
    /// <see cref="SoccerPlay.ChoosePass"/> picks within ±<see cref="TapPassConeDegrees"/> of where the camera looks (the
    /// weakest kick that way when there is none); held longer, it charges the kick.
    /// </summary>
    public float TapPassSeconds { get; set; } = 0.15f;
    public float TapPassConeDegrees { get; set; } = 35f;

    /// <summary>
    /// Nobody plays perfectly: a kick's direction is off by a normal angle of σ <see cref="AimErrorDegrees"/>, its
    /// strength by up to ±<see cref="StrengthError"/>, each decision's scores by up to ±<see cref="ScoreJitter"/>. Each
    /// player's stats (<see cref="SoccerStats"/>, drawn once in −1 … 1) scale its aim error by up to
    /// ±<see cref="AccuracySpread"/>, its speed by ±<see cref="PaceSpread"/>, its weight on forward passes by
    /// ±<see cref="VisionSpread"/>, and shift its will to shoot and dribble by ±<see cref="AggressionSpread"/>.
    /// </summary>
    public float AimErrorDegrees { get; set; } = 4f;
    public float StrengthError { get; set; } = 0.1f;
    public float ScoreJitter { get; set; } = 0.15f;
    public float AccuracySpread { get; set; } = 0.5f;
    public float PaceSpread { get; set; } = 0.1f;
    public float VisionSpread { get; set; } = 0.3f;
    public float AggressionSpread { get; set; } = 0.15f;

    /// <summary>Slide tackle: burst, getting up, cooldown from the start and immunity after a stun.</summary>
    public float SlideSpeed { get; set; } = 12f;
    /// <summary>The human's burst (m/s): twice the NPCs' (the user's call, 2026-11-05).</summary>
    public float PlayerSlideSpeed { get; set; } = 24f;
    public float SlideSeconds { get; set; } = 0.6f;
    public float SlideGetUpSeconds { get; set; } = 0.65f;
    public float SlideCooldownSeconds { get; set; } = 4f;
    /// <summary>
    /// Jumps and headers (<see cref="SoccerHeader"/>): the jump's height (m, times the size) and the wait after landing (s);
    /// a jumping head meets the ball within <see cref="HeaderReach"/> (m) plus its radius; a header goes at the goal within
    /// <see cref="HeaderShotMeters"/> of it, else to the freest team-mate <see cref="HeaderPassMin"/> … <see cref="HeaderPassMax"/>
    /// (m) away, turned by up to ±<see cref="HeaderSpreadDegrees"/>.
    /// </summary>
    public float JumpHeight { get; set; } = 1f;
    /// <summary>The human's jump height (m, times the size): 1.5 times the NPCs' (the user's call, 2026-11-06).</summary>
    public float PlayerJumpHeight { get; set; } = 1.5f;
    public float JumpCooldownSeconds { get; set; } = 0.4f;
    public float HeaderReach { get; set; } = 0.7f;
    public float HeaderShotMeters { get; set; } = 30f;
    public float HeaderPassMin { get; set; } = 8f;
    public float HeaderPassMax { get; set; } = 30f;
    public float HeaderSpreadDegrees { get; set; } = 8f;
    /// <summary>
    /// The share (0–1) of balls coming at an NPC's head that it receives instead of heading, when the ball also comes down to
    /// its chest nearby (<see cref="SoccerHeader.CanReceive"/>): it stays down and the trapped ball goes into its dribble.
    /// One seeded draw per ball. 0: always head.
    /// </summary>
    public float ReceiveShare { get; set; } = 0.5f;

    /// <summary>The human's cooldown from a slide's start (s): 0, so it may slide again as soon as it is up.</summary>
    public float PlayerSlideCooldownSeconds { get; set; } = 0f;
    public float SlideImmunitySeconds { get; set; } = 0.9f;
    /// <summary>Contact: the extended foot ahead of the hips, its sweep radius and height, and the ball's knock speed/spread.</summary>
    public float SlideFootAhead { get; set; } = 0.85f;
    public float SlideRadius { get; set; } = 0.4f;
    public float SlideHeight { get; set; } = 0.65f;
    public float SlideBallSpeed { get; set; } = 12f;
    public float SlideSpreadDegrees { get; set; } = 15f;
    /// <summary>NPC tackle attempt per team think: an opposing dribbler this far ahead, within this facing angle.</summary>
    public float SlideMinMeters { get; set; } = 3f;
    public float SlideMaxMeters { get; set; } = 4f;
    public float SlideConeDegrees { get; set; } = 55f;
    public float SlideChance { get; set; } = 0.35f;

    /// <summary>
    /// Possession (<see cref="SoccerPossession"/>): a touch by the other team takes it after
    /// <see cref="PossessionGrace"/> (s); a ball nobody touched for <see cref="LooseSeconds"/> is nobody's.
    /// </summary>
    public float PossessionGrace { get; set; } = 0.5f;
    public float LooseSeconds { get; set; } = 4f;
    /// <summary>A kick-off is taken once everyone is within <see cref="KickOffArrive"/> m of its spot, or after <see cref="KickOffTimeout"/> s.</summary>
    public float KickOffTimeout { get; set; } = 6f;
    public float KickOffArrive { get; set; } = 2f;
    /// <summary>
    /// Room for the human (<see cref="SoccerTeams.MakeRoom"/>): team-mates keep <see cref="HumanRoomMates"/> (m) from it and
    /// step out of the lane <see cref="HumanLaneMeters"/> long, <see cref="HumanLaneHalfWidth"/> to each side, ahead of its
    /// run; opponents other than the one attacking it keep <see cref="HumanRoomOpponents"/>.
    /// </summary>
    public float HumanRoomMates { get; set; } = 4f;
    public float HumanRoomOpponents { get; set; } = 6f;
    public float HumanLaneMeters { get; set; } = 10f;
    public float HumanLaneHalfWidth { get; set; } = 2.5f;

    /// <summary>At a kick-in, corner or goal kick the opponents keep this far (m) from the ball's spot (the laws' 9.15 m).</summary>
    public float RestartDistance { get; set; } = 9.15f;
    /// <summary>After this long out of play (s) the ball and its restart's taker vanish in a puff and appear on the spot (the user's call, 2026-11-05).</summary>
    public float RestartTeleportSeconds { get; set; } = 2f;
    /// <summary>A restart's taker that can get behind the spot within this long (s) at its running pace walks there instead of poofing (0 = always poofs).</summary>
    public float RestartWalkSeconds { get; set; } = 3f;
    /// <summary>
    /// Support spots (<see cref="SoccerSupport"/>): while its team has the ball, a midfielder or forward that doesn't go for it
    /// takes the best spot up to <see cref="SupportReachMeters"/> from its home spot, <see cref="SupportMinMeters"/> …
    /// <see cref="SupportMaxMeters"/> from the ball, whose line from the ball a low pass beats every opponent along by
    /// <see cref="SupportMarginSeconds"/> (s) (or a lob landing there), <see cref="SupportSpacingMeters"/> from the team-mates' spots, weighing <see cref="SupportAheadWeight"/>
    /// per 10 m ahead of the ball; a forward also looks <see cref="SupportBehindMeters"/> behind the opponents' last defender.
    /// </summary>
    public bool SupportSpots { get; set; } = true;
    public float SupportMinMeters { get; set; } = 10f;
    public float SupportMaxMeters { get; set; } = 30f;
    public float SupportReachMeters { get; set; } = 12f;
    public float SupportMarginSeconds { get; set; } = 0.1f;
    public float SupportSpacingMeters { get; set; } = 8f;
    public float SupportAheadWeight { get; set; } = 1f;
    public float SupportBehindMeters { get; set; } = 4f;

    /// <summary>How often (s) the team brain picks the chasers and the home spots anew.</summary>
    public float ThinkSeconds { get; set; } = 0.2f;

    /// <summary><paramref name="line"/>'s band (shares of the way to the goal attacked), sorted and kept within 0 … 1.</summary>
    public (float From, float To) Band(SoccerLine line)
    {
        (float a, float b) = line switch
        {
            SoccerLine.Defence => (DefenceFrom, DefenceTo),
            SoccerLine.Midfield => (MidfieldFrom, MidfieldTo),
            _ => (AttackFrom, AttackTo),
        };
        a = Math.Clamp(float.IsFinite(a) ? a : 0f, 0f, 1f);
        b = Math.Clamp(float.IsFinite(b) ? b : 1f, 0f, 1f);
        return (MathF.Min(a, b), MathF.Max(a, b));
    }
}

/// <summary>
/// Where a team's field players stand (docs/soccer.md, *Positions*; Kick Off, Sensible Soccer, Buckland's
/// <i>Simple Soccer</i>): the 4-4-2 in pitch fractions (<see cref="Spots"/>), one table for both teams,
/// mirrored by the goal each attacks. A team's own frame: <c>along</c> from 0 on its own goal line to 1 on
/// the line of the goal it attacks, <c>across</c> from 0 on its left touchline to 1 on its right, facing that
/// goal (<see cref="ToWorld"/>, <see cref="ToTeam"/>). A home spot (<see cref="Home"/>) is the formation spot
/// shifted by a share of the ball's offset from the middle, pushed up or dropped back by possession, and kept
/// in the role's band and the field; a kick-off spot (<see cref="KickOff"/>) the formation pressed into the
/// own half, out of the centre circle. Plain functions; positions world XZ.
/// </summary>
public static class SoccerFormation
{
    /// <summary>How many roles a formation has: the field players of a team (<see cref="SoccerRole"/>).</summary>
    public const int Roles = 10;

    /// <summary>
    /// The 4-4-2 with the ball on the centre spot and nobody's (x along, y across, the team's own frame),
    /// indexed by <see cref="SoccerRole"/>.
    /// </summary>
    public static readonly Vector2[] Spots =
    [
        new(0.30f, 0.12f), new(0.26f, 0.38f), new(0.26f, 0.62f), new(0.30f, 0.88f),
        new(0.47f, 0.12f), new(0.44f, 0.38f), new(0.44f, 0.62f), new(0.47f, 0.88f),
        new(0.62f, 0.38f), new(0.62f, 0.62f),
    ];

    /// <summary>The centre circle's radius (m, a real pitch's 9.15 m, as <see cref="PitchMarkings"/> draws it).</summary>
    public const float CentreCircleRadius = 9.15f;
    /// <summary>A kick-off spot lies along the own goal by this share of its formation spot, then at least this far (m) outside the centre circle.</summary>
    public const float KickOffShare = 0.72f, KickOffCircleMargin = 1f;
    /// <summary>The kicking-off team's forwards stand this far (m) to either side of the centre spot and behind the halfway line.</summary>
    public const float KickOffForwardGap = 3f, KickOffBehind = 0.5f;

    /// <summary>The line <paramref name="role"/> plays in.</summary>
    public static SoccerLine LineOf(SoccerRole role) => role switch
    {
        <= SoccerRole.RightBack => SoccerLine.Defence,
        <= SoccerRole.RightMid => SoccerLine.Midfield,
        _ => SoccerLine.Attack,
    };

    /// <summary>Whether <paramref name="role"/> plays on a wing (the full-backs and wide mids): it follows the ball less across.</summary>
    public static bool Wide(SoccerRole role) => role is SoccerRole.LeftBack or SoccerRole.RightBack or SoccerRole.LeftMid or SoccerRole.RightMid;

    /// <summary>A point of the own frame of a team attacking goal <paramref name="attacks"/> (<see cref="MobGoalie.GoalOf"/>) in world XZ.</summary>
    public static Vector2 ToWorld(PlayingField field, int attacks, Vector2 team) =>
        attacks == 0 ? field.At(team.X, team.Y) : field.At(1f - team.X, 1f - team.Y);

    /// <summary><paramref name="world"/> (XZ) in the own frame of a team attacking goal <paramref name="attacks"/>.</summary>
    public static Vector2 ToTeam(PlayingField field, int attacks, Vector2 world)
    {
        Vector2 d = world - field.Centre;
        var uv = new Vector2(d.Dot(field.Along) / field.Length + 0.5f, d.Dot(field.Across) / field.Width + 0.5f);
        return attacks == 0 ? uv : Vector2.One - uv;
    }

    /// <summary>
    /// The home spot (world XZ) of <paramref name="role"/> in the team attacking goal <paramref name="attacks"/>,
    /// the ball at <paramref name="ball"/> (world XZ; beyond the lines it counts as on them): its formation spot
    /// plus <see cref="SoccerSettings.BallShiftAlong"/> of the ball's offset from the middle along the pitch and
    /// <see cref="SoccerSettings.BallShiftAcross"/> (a wide role <see cref="SoccerSettings.WideShiftAcross"/>)
    /// across it, moved up by <see cref="SoccerSettings.PushUpMeters"/> attacking or back by
    /// <see cref="SoccerSettings.DropBackMeters"/> defending, then kept in its line's band and
    /// <see cref="SoccerSettings.FieldMarginMeters"/> inside the field.
    /// </summary>
    public static Vector2 Home(PlayingField field, int attacks, SoccerRole role, Vector2 ball, SoccerStance stance, SoccerSettings settings)
    {
        Vector2 spot = Spots[(int)role];
        Vector2 b = ToTeam(field, attacks, ball).Clamp(Vector2.Zero, Vector2.One);
        float across = Wide(role) ? settings.WideShiftAcross : settings.BallShiftAcross;
        float push = stance switch
        {
            SoccerStance.Attacking => MathF.Max(0f, settings.PushUpMeters),
            SoccerStance.Defending => -MathF.Max(0f, settings.DropBackMeters),
            _ => 0f,
        };
        float a = spot.X + settings.BallShiftAlong * (b.X - 0.5f) + push / field.Length;
        float c = spot.Y + across * (b.Y - 0.5f);
        (float from, float to) = settings.Band(LineOf(role));
        a = Math.Clamp(a, from, to);
        return ToWorld(field, attacks, Inside(field, new Vector2(a, c), MathF.Max(0f, settings.FieldMarginMeters)));
    }

    /// <summary>
    /// The kick-off spot (world XZ) of <paramref name="role"/> in the team attacking goal <paramref name="attacks"/>:
    /// in its own half, its formation spot pressed toward its own goal line (<see cref="KickOffShare"/>) and kept
    /// <see cref="KickOffCircleMargin"/> outside the centre circle; but the two forwards of the
    /// <paramref name="kicking"/> team stand beside the centre spot, <see cref="KickOffForwardGap"/> to either side.
    /// </summary>
    public static Vector2 KickOff(PlayingField field, int attacks, SoccerRole role, bool kicking)
    {
        float half = 0.5f - KickOffBehind / field.Length;
        if (kicking && LineOf(role) == SoccerLine.Attack)
        {
            float side = role == SoccerRole.LeftForward ? -1f : 1f;
            return ToWorld(field, attacks, new Vector2(half, 0.5f + side * KickOffForwardGap / field.Width));
        }
        Vector2 spot = Spots[(int)role];
        Vector2 world = ToWorld(field, attacks, new Vector2(MathF.Min(spot.X * KickOffShare, half), spot.Y));
        // Out of the centre circle: pushed straight away from the centre spot (it lies in the own half, so
        // that stays there).
        float clear = CentreCircleRadius + KickOffCircleMargin;
        Vector2 off = world - field.Centre;
        if (off.LengthSquared() < clear * clear)
            world = field.Centre + off.Normalized() * clear;
        return world;
    }

    /// <summary>A point of the team's frame kept <paramref name="margin"/> m inside the lines.</summary>
    public static Vector2 Inside(PlayingField field, Vector2 team, float margin)
    {
        float ma = MathF.Min(0.5f, margin / field.Length), mc = MathF.Min(0.5f, margin / field.Width);
        return new Vector2(Math.Clamp(team.X, ma, 1f - ma), Math.Clamp(team.Y, mc, 1f - mc));
    }
}
