using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace KingLastPiece
{
    /// <summary>
    /// The title's mode switch as a slide (push) transition. The two modes' titles are separate scenes, so the old
    /// screen is photographed, held over the load, and then pushed out sideways by a photograph of the new title's
    /// first settled frame; the live title is revealed when the slide ends. The two pictures overlap at the seam and
    /// melt into each other across a wide soft band, so the move reads as one pan through a continuous room.
    /// </summary>
    public sealed class TitleSlide : MonoBehaviour
    {
        /// <summary>Seconds the slide takes (unscaled).</summary>
        const float Duration = 0.4f;
        /// <summary>Frames the new scene gets to set itself up under the held old screen.</summary>
        const int SettleFrames = 3;
        /// <summary>Width of the soft seam at mid-slide, as a share of the screen, and the strips it is drawn with.</summary>
        const float SeamWidth = 0.34f;
        const int SeamStrips = 64;

        static TitleSlide instance;
        Texture2D from, to;
        float t;
        int direction;
        bool covering, sliding;

        /// <summary>
        /// Loads <paramref name="scene"/> behind a slide. <paramref name="direction"/> +1: the new title comes in from the
        /// right (the old one leaves to the left); -1: from the left.
        /// </summary>
        public static void Go(string scene, int direction)
        {
            if (instance == null)
            {
                var go = new GameObject("Title Slide");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<TitleSlide>();
            }
            instance.StopAllCoroutines();
            instance.Clear();
            instance.StartCoroutine(instance.Run(scene, direction >= 0 ? 1 : -1));
        }

        IEnumerator Run(string scene, int dir)
        {
            direction = dir;
            yield return new WaitForEndOfFrame();
            from = Photograph();
            covering = true;
            SceneManager.LoadScene(scene);
            for (int i = 0; i < SettleFrames; i++) yield return null;

            // One frame without the cover to photograph the new title, covered again before it is presented.
            covering = false;
            yield return new WaitForEndOfFrame();
            to = Photograph();
            DrawOverFrame(from);

            sliding = true;
            t = 0f;
            while (t < Duration)
            {
                t += Time.unscaledDeltaTime;
                yield return null;
            }
            Clear();
        }

        /// <summary>
        /// The frame just rendered, as a texture that draws back at the same brightness: the screenshot's bytes are
        /// display (sRGB) values, so they go into an sRGB texture (the captured one is read as linear in a linear-space
        /// project and would come out washed).
        /// </summary>
        static Texture2D Photograph()
        {
            var shot = ScreenCapture.CaptureScreenshotAsTexture();
            if (shot == null) return null;
            var picture = new Texture2D(shot.width, shot.height, shot.format, false, false)
            {
                wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave,
            };
            picture.LoadRawTextureData(shot.GetRawTextureData<byte>());
            picture.Apply(false, true);
            Destroy(shot);
            return picture;
        }

        static void DrawOverFrame(Texture texture)
        {
            if (texture == null) return;
            RenderTexture.active = null;
            GL.PushMatrix();
            GL.LoadPixelMatrix(0f, Screen.width, Screen.height, 0f);
            Graphics.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), texture);
            GL.PopMatrix();
        }

        void OnGUI()
        {
            if (Event.current.type != EventType.Repaint) return;
            GUI.depth = -1000;   // over the HUD
            float w = Screen.width, h = Screen.height;
            if (covering && from != null)
            {
                GUI.DrawTexture(new Rect(0f, 0f, w, h), from);
                return;
            }
            if (!sliding || from == null || to == null) return;
            float k = Mathf.Clamp01(t / Duration);
            float e = k * k * (3f - 2f * k);
            // The old picture slides out whole; the new one follows, overlapping its trailing edge by a band that
            // opens to full width mid-slide and closes again, and fades in across that band.
            float fromX = -direction * w * e;
            float overlap = Mathf.Round(SeamWidth * w * Mathf.Sin(e * Mathf.PI));
            float toX = fromX + direction * (w - overlap);
            GUI.DrawTexture(new Rect(fromX, 0f, w, h), from);
            if (overlap < 2f)
            {
                GUI.DrawTexture(new Rect(toX, 0f, w, h), to);
                return;
            }
            // Solid part of the new picture (everything past the band on its far side)...
            float u = overlap / w;
            var solid = direction > 0 ? new Rect(toX + overlap, 0f, w - overlap, h) : new Rect(toX, 0f, w - overlap, h);
            var solidUv = direction > 0 ? new Rect(u, 0f, 1f - u, 1f) : new Rect(0f, 0f, 1f - u, 1f);
            GUI.DrawTextureWithTexCoords(solid, to, solidUv, true);
            // ...and its leading band, strip by strip from transparent (at the seam's outer edge) to opaque.
            Color keep = GUI.color;
            float strip = overlap / SeamStrips;
            for (int i = 0; i < SeamStrips; i++)
            {
                float a = (i + 0.5f) / SeamStrips;
                a = a * a * (3f - 2f * a);
                // i counts inward from the band's outer edge, whichever side that is.
                float offset = direction > 0 ? i * strip : w - (i + 1) * strip;
                GUI.color = new Color(1f, 1f, 1f, a);
                GUI.DrawTextureWithTexCoords(new Rect(toX + offset, 0f, strip + 0.5f, h), to,
                    new Rect(offset / w, 0f, strip / w, 1f), true);
            }
            GUI.color = keep;
        }

        void Clear()
        {
            covering = sliding = false;
            if (from != null) Destroy(from);
            if (to != null) Destroy(to);
            from = to = null;
        }

        void OnDestroy()
        {
            Clear();
            if (instance == this) instance = null;
        }
    }
}
