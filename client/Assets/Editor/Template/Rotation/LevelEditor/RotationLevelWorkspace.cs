using Rotation.Levels;
using UnityEngine;

namespace Rotation.LevelEditor
{
    // Transient Undo target, not a second source asset. Its own MonoScript preserves unsaved drafts through reloads.
    public sealed class RotationLevelWorkspace : ScriptableObject
    {
        public RotationLevelDocument document;
    }
}
