using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace KingLastPiece.EditorTools
{
    /// <summary>
    /// The board and what hugs it are baked at 2 m squares and laid out again at runtime
    /// (<see cref="ArenaBoard.FitTiles"/>/<see cref="ArenaBoard.Resize"/>, <see cref="ChessTableFit"/>). Static batching
    /// freezes a renderer where it was baked, so a batched square stays put while its unbatched neighbours move: the
    /// title showed one square (the only one left out of a batch after the last bake) slid over its neighbours, and the
    /// rest of the board kept its baked size. While each scene goes into the build (and into Play mode) this keeps those
    /// objects out of static batching; their lightmaps and the other static flags stay as baked. The scene files are
    /// untouched.
    /// </summary>
    sealed class MovableBoardBatching : IProcessSceneWithReport
    {
        public int callbackOrder => 0;

        public void OnProcessScene(UnityEngine.SceneManagement.Scene scene, BuildReport report)
        {
            foreach (var board in Object.FindObjectsByType<ArenaBoard>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Unbatch(board.transform);
            foreach (var table in Object.FindObjectsByType<ChessTableFit>(FindObjectsInactive.Include, FindObjectsSortMode.None))
                Unbatch(table.transform);
        }

        static void Unbatch(Transform root)
        {
            foreach (var t in root.GetComponentsInChildren<Transform>(true))
            {
                var flags = GameObjectUtility.GetStaticEditorFlags(t.gameObject);
                if ((flags & StaticEditorFlags.BatchingStatic) != 0)
                    GameObjectUtility.SetStaticEditorFlags(t.gameObject, flags & ~StaticEditorFlags.BatchingStatic);
            }
        }
    }
}
