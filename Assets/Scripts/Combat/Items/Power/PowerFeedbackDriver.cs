using UnityEngine;

namespace KingLastPiece
{
    /// <summary>
    /// Keeps <see cref="PowerFeedback"/> (the 무쌍 mode's power feel) in the King's hub during endless runs only: re-added
    /// after a new run clears the hub, removed outside endless so normal mode stays as it was.
    /// </summary>
    public class PowerFeedbackDriver : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (FindAnyObjectByType<PowerFeedbackDriver>() != null) return;
            var go = new GameObject("Power Feedback Driver");
            DontDestroyOnLoad(go);
            go.AddComponent<PowerFeedbackDriver>();
        }

        void Update()
        {
            var g = GameManager.Instance;
            var p = g != null ? g.Player : null;
            if (p == null) return;
            bool want = g.MusouItems;
            bool has = p.Hub.Has(PowerFeedback.EffectId);
            if (want && !has) p.Hub.Add(PowerFeedback.EffectId);
            else if (!want && has) p.Hub.Remove(PowerFeedback.EffectId);
        }
    }
}
