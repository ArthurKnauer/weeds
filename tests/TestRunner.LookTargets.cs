using Godot;

namespace Meadow.Tests;

public partial class TestRunner
{
    [Test("Look target: a dribbler looks ahead; everyone else looks at the dribbler's head, over the ghost and the ball; with no dribbler the ghost collecting, else the ball")]
    private static void LookTargetChoice()
    {
        Vector3 head = new(1f, 1.7f, 2f), ghost = new(5f, 3f, 5f), ball = new(7f, 0.3f, 7f);
        Check(LookTargets.Choose(true, head, null, ball) == null, "the dribbler looks ahead");
        Check(LookTargets.Choose(true, head, ghost, ball) == null, "the dribbler looks ahead, ghost or not");
        Check(LookTargets.Choose(false, head, null, ball) == head, "another looks at the dribbler's head, not the ball");
        Check(LookTargets.Choose(false, head, ghost, ball) == head, "the dribbler outranks the ghost");
        Check(LookTargets.Choose(false, null, ghost, ball) == ghost, "no dribbler: the ghost collecting");
        Check(LookTargets.Choose(false, null, null, ball) == ball, "no dribbler, no ghost: the ball");
        Check(LookTargets.Choose(false, null, null, null) == null, "nothing to look at: ahead");
    }
}
