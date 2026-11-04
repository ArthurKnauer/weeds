using System.Threading.Tasks;
using Godot;

namespace Meadow.Tests;

// Tests of the mobs' tuning (docs/spooky-mobs.md, task 9): every kind's settings
// validate, the panel tunes them per kind and live, saves them per kind, keeps an
// out-of-range value out, moves the old skeleton keys and ignores removed ones; marked
// [Test], run by TestRunner.
public partial class TestRunner
{
    [Test("Mob kinds: the defaults validate, out-of-range values don't")]
    private static void MobKindSettingsValidate()
    {
        foreach (MobKindSettings kind in MobKindSettings.Defaults())
            Check(kind.Validate().Count == 0, $"{kind.Kind}: {string.Join(" ", kind.Validate())}");

        (string What, System.Action<MobKindSettings> Break)[] broken =
        {
            ("a negative walk speed", k => k.Brain.WalkSpeed = -1f),
            ("a wander turn rate of 0 (a turn would never end)", k => k.Brain.TurnRateDegrees = 0f),
            ("a negative weight", k => k.Brain.WaitWeight = -0.1f),
            ("Beta a of 0", k => k.Brain.TurnBetaA = 0),
            ("a negative radius", k => k.Radius = -0.3f),
            ("a squash beyond MaxSquash", k => k.MimicSquash = 0.95f),
            ("a shock squash beyond MaxShockSquash", k => k.ShockSquash = 0.6f),
            ("a negative act gap", k => k.ActGapMinSeconds = -1f),
            ("a negative act weight", k => k.HeadSpinWeight = -0.5f),
            ("a negative stun", k => k.StunSeconds = -1f),
            ("a negative squashed time", k => k.SquashedSeconds = -1f),
            ("a negative stomp bounce", k => k.StompBounce = -0.5f),
            ("a negative knock back", k => k.StunKnockMinMeters = -1f),
            ("a negative shatter lift", k => k.ShatterLift = -1f),
            ("an infinite shatter spin", k => k.ShatterSpinDegrees = float.PositiveInfinity),
            ("a negative steal radius", k => k.StealRadius = -1f),
            ("a negative steal ball radius", k => k.StealBallRadius = -1f),
            ("a NaN time", k => k.NapMinSeconds = float.NaN),
            ("an infinite pitch", k => k.NapPitchDegrees = float.PositiveInfinity),
        };
        foreach (var (what, breakIt) in broken)
        {
            MobKindSettings kind = MobKindSettings.Defaults()[(int)MobKind.Zombie];
            breakIt(kind);
            Check(kind.Validate().Count == 1, $"{what}: {kind.Validate().Count} problems");
        }

        MobKindSettings fine = MobKindSettings.Defaults()[(int)MobKind.Mummy];
        fine.Brain.WalkMin = 50f; // above WalkMax: the brain draws from the range either way round
        fine.NapPitchDegrees = 90f;
        fine.DizzySpinDegrees = -90f;
        Check(fine.Validate().Count == 0, $"min above max, a front nap or a spin to the right: {string.Join(" ", fine.Validate())}");
    }

    /// <summary>The skeleton's settings that went: the collapse (task 19) and its rattle (task 20, now the shock's ShockRollDegrees and ShockHz).</summary>
    private static readonly string[] RemovedSkeletonKeys = ["CollapseMinSpeed", "CollapseSeconds", "CollapseSquash", "RattleDegrees", "RattleHz"];

    [Test("Mobs tab: each kind's settings act live, save per kind, reject bad values; old keys become the skeleton's, removed ones are ignored")]
    private async Task MobTuningPerKind()
    {
        Node main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
        AddChild(main);
        var panel = main.GetNode<TuningPanel>("Hud/TuningPanel");
        var mobs = main.GetNode<Mobs>("Mobs");
        try
        {
            await NextFrame();
            MobKindSettings skeleton = mobs.KindSettings(MobKind.Skeleton);
            MobKindSettings zombie = mobs.KindSettings(MobKind.Zombie);
            MobKindSettings tree = mobs.KindSettings(MobKind.Tree);
            float zombieWalk = zombie.Brain.WalkSpeed, creep = tree.CreepSpeed;
            Check(!ReferenceEquals(skeleton.Brain, zombie.Brain), "each kind has its own wander brain settings");

            // A file saved before task 9: the skeleton's brain under [Mobs], next to the count.
            var old = new ConfigFile();
            old.SetValue("Mobs", "WalkSpeed", 0.7f);
            old.SetValue("Mobs", "TurnBetaB", 9);
            old.SetValue("Mobs.zombie", "StealRadius", 2.5f);
            old.SetValue("Mobs.mummy", TuningLayout.MobSpawnWeight, 0.9f);
            old.SetValue("Mobs.tree", "CreepSpeed", -1f); // out of range: kept out
            old.SetValue("Mobs.tree", "WatchRadius", 3f);
            // The collapse's keys, removed in spooky-mobs task 19 (the rattle's in task 20, renamed for
            // the shock), beside a key that still exists.
            foreach (string removed in RemovedSkeletonKeys)
                old.SetValue("Mobs.skeleton", removed, 0.6f); // valid then, and not a default
            old.SetValue("Mobs.skeleton", "MimicRadius", 12f);
            panel.ApplyValues(old);

            Check(skeleton.Brain.WalkSpeed == 0.7f, $"the old WalkSpeed key sets the skeleton's walk speed: {skeleton.Brain.WalkSpeed}");
            Check(skeleton.Brain.TurnBetaB == 9, $"the old TurnBetaB key (an int) sets the skeleton's: {skeleton.Brain.TurnBetaB}");
            Check(zombie.Brain.WalkSpeed == zombieWalk, "the old keys leave the other kinds alone");
            Check(zombie.StealRadius == 2.5f, $"the zombie's steal radius is the one the brain reads: {zombie.StealRadius}");
            Check(mobs.KindWeight(MobKind.Mummy) == 0.9f, $"the mummy's spawn weight: {mobs.KindWeight(MobKind.Mummy)}");
            Check(tree.CreepSpeed == creep, $"a negative creep speed is rejected, the tree keeps {creep}: {tree.CreepSpeed}");
            Check(tree.WatchRadius == 3f, "the tree's watch radius is set");
            Check(skeleton.MimicRadius == 12f, $"a file with the collapse's removed keys still loads the others: mimic radius {skeleton.MimicRadius}");

            ConfigFile saved = panel.ChangedValues();
            Check(!saved.HasSectionKey("Mobs", "WalkSpeed"), "the old key is not saved again");
            Check(saved.HasSectionKey("Mobs.skeleton", "WalkSpeed") && saved.HasSectionKey("Mobs.skeleton", "TurnBetaB"), "the skeleton's keys are saved in its section");
            Check(saved.HasSectionKey("Mobs.zombie", "StealRadius") && saved.HasSectionKey("Mobs.mummy", TuningLayout.MobSpawnWeight)
                && saved.HasSectionKey("Mobs.tree", "WatchRadius"), "each kind's values are saved in its section");
            Check(!saved.HasSectionKey("Mobs.tree", "CreepSpeed"), "the rejected value is not saved");
            foreach (string removed in RemovedSkeletonKeys)
                Check(!saved.HasSectionKey("Mobs.skeleton", removed), $"the removed key {removed} is saved again");

            var both = new ConfigFile();
            both.SetValue("Mobs", "WalkSpeed", 0.5f);
            both.SetValue("Mobs.skeleton", "WalkSpeed", 1.5f);
            panel.ApplyValues(both);
            Check(skeleton.Brain.WalkSpeed == 1.5f, $"a new key wins over the old one: {skeleton.Brain.WalkSpeed}");

            panel.ResetAll();
            Check(panel.ChangedValues().GetSections().Length == 0, "reset all returns every kind's value and the mix to their defaults");
            Check(skeleton.Brain.WalkSpeed != 0.7f && zombie.StealRadius != 2.5f, "reset all reaches the kinds' settings");
        }
        finally
        {
            panel.ResetAll();
            RemoveChild(main);
            main.Free();
            Input.MouseMode = Input.MouseModeEnum.Visible;
        }
    }
}
