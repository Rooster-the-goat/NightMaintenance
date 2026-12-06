using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Every 3D label (task panels, door signs, the TV's caption) gets a material that respects walls.
    // Unity's built-in font material draws on top of everything, so labels from all over the building
    // showed through the walls as tiny white specks.
    public partial class NMGame
    {
        readonly Dictionary<Font, Material> textMats = new Dictionary<Font, Material>();
        float textFixT;
        Shader text3D; bool text3DTried;

        public Material TextMat(Font f)
        {
            if (f == null) return null;
            if (!text3DTried) { text3DTried = true; text3D = Shader.Find("NightMaintenance/Text3D"); if (text3D == null) Debug.LogWarning("NightMaintenance: the Text3D shader is missing (Resources/NMText3D.shader); 3D labels will show through walls."); }
            if (text3D == null) return f.material;
            if (!textMats.TryGetValue(f, out var m) || m == null)
            {
                m = new Material(text3D) { name = "Text3D " + f.name, mainTexture = f.material.mainTexture };
                textMats[f] = m;
            }
            if (m.mainTexture != f.material.mainTexture) m.mainTexture = f.material.mainTexture;   // a dynamic font can rebuild its atlas
            return m;
        }

        // (from Update) once a second: any TextMesh still on the font's own material gets the wall-respecting one
        // Belt and braces: a label you can't actually see (far away, or with a wall in the way) is switched off,
        // so even if a graphics card ignores the shader's depth test, nothing glows through the walls.
        readonly List<MeshRenderer> worldText = new List<MeshRenderer>();
        const float TEXT_NEAR = 3f, TEXT_FAR = 16f;
        void FixWorldText(float dt)
        {
            if ((textFixT -= dt) <= 0)
            {
                textFixT = 1f;
                worldText.Clear();
                foreach (var tm in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
                {
                    if (tm.font == null) continue;
                    var r = tm.GetComponent<MeshRenderer>();
                    if (r == null) continue;
                    var want = TextMat(tm.font);
                    if (want != null && r.sharedMaterial != want) r.sharedMaterial = want;
                    int L = tm.gameObject.layer;
                    if (L == FP_LAYER || L == VIEW_LAYER) { r.enabled = true; continue; }   // your own hands' / minigame labels
                    worldText.Add(r);
                }
            }
            if (cam == null) return;
            var eye = cam.transform.position;
            for (int i = 0; i < worldText.Count; i++)
            {
                var r = worldText[i];
                if (r == null) continue;
                var at = r.bounds.center;
                var to = at - eye; float d = to.magnitude;
                bool show;
                if (d < TEXT_NEAR) show = true;
                else if (d > TEXT_FAR) show = false;
                else show = !Physics.Linecast(eye, at - to / d * 0.12f, ~0, QueryTriggerInteraction.Ignore);
                if (r.enabled != show) r.enabled = show;
            }
        }
    }
}
