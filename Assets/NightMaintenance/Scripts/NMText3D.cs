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
        void FixWorldText(float dt)
        {
            if ((textFixT -= dt) > 0) return;
            textFixT = 1f;
            foreach (var tm in FindObjectsByType<TextMesh>(FindObjectsSortMode.None))
            {
                if (tm.font == null) continue;
                var r = tm.GetComponent<MeshRenderer>();
                var want = TextMat(tm.font);
                if (r != null && want != null && r.sharedMaterial != want) r.sharedMaterial = want;
            }
        }
    }
}
