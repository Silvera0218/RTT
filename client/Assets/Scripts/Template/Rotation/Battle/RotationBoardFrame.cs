using System;
using System.Collections.Generic;
using System.Linq;
using Rotation.Levels;

namespace Rotation.Battle
{
    /// <summary>Prepared once per demo step; playback never clones model state or builds lookup tables.</summary>
    public sealed class RotationBoardFrame
    {
        internal readonly RotationCell[] Target;
        internal readonly RotationBoardCell[] Active, Ghost, Displayed;
        internal readonly Dictionary<int, RotationBoardCell> After;
        internal readonly HashSet<int> Before;
        internal readonly RotationBattleEvent Animation;
        internal readonly float Radius, MinY, MaxY;
        public RotationBoardFrame(RotationBattleSimulation model, RotationBattleEvent animation = null, bool showActive = true)
        {
            Animation = animation; Target = animation?.Target ?? model.Target;
            Active = animation == null && showActive ? model.ActiveCells() : Array.Empty<RotationBoardCell>();
            Ghost = animation == null && showActive ? model.Ghost() : Array.Empty<RotationBoardCell>();
            Displayed = animation?.Before ?? model.Snapshot.board.ToArray();
            Before = animation == null ? null : new HashSet<int>(animation.Before.Select(c => c.id));
            After = animation?.After.ToDictionary(c => c.id);
            if (animation?.Kind == RotationBattleEventKind.Compact || animation?.Kind == RotationBattleEventKind.Effect)
                Displayed = Displayed.Concat(animation.After.Where(c => !Before.Contains(c.id))).ToArray();
            Radius = 3;
            foreach (var c in Target) Radius = Math.Max(Radius, Math.Max(Math.Abs(c.x), Math.Abs(c.y)));
            foreach (var c in Displayed.Concat(animation?.After ?? Displayed))
                Radius = Math.Max(Radius, (float)Math.Sqrt(c.x * c.x + c.y * c.y));
            MinY = -Radius; MaxY = Math.Max(Radius, model.SpawnHeight + 2);
            foreach (var c in Active.Concat(Ghost))
            { Radius = Math.Max(Radius, Math.Abs(c.x)); MinY = Math.Min(MinY, c.y); MaxY = Math.Max(MaxY, c.y); }
        }
    }

}
