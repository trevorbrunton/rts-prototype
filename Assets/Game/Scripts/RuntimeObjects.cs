using UnityEngine;

namespace RTS
{
    internal static class RuntimeObjects
    {
        /// <summary>Releases an object created by the game, including in EditMode where frames do not advance.</summary>
        internal static void Destroy(Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Object.Destroy(value);
            else Object.DestroyImmediate(value);
        }
    }
}
