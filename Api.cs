using Sons.Ai.Vail;

namespace Captives;

// For other mods: who on the island belongs to a camp. The answers are the same on the host, on clients and on a server.
public static class Api
{
    // On a rope, at a post or a thrall: not an enemy (any more).
    public static bool IsOurs(VailActor actor) => Camp.Held(actor);

    // Broken: it follows, works and fights for the players.
    public static bool IsThrall(VailActor actor) => Camp.Of(actor) is { R.Stage: Stage.Thrall };

    // Beaten in a fight: it lies on the ground until someone helps it up.
    public static bool IsDown(VailActor actor) => Camp.Of(actor) is { } c && (c.R.Down > 0 || c.IsDown);

    // What it is called (null: not one of ours).
    public static string NameOf(VailActor actor) => Camp.Of(actor)?.R.Name;
}
