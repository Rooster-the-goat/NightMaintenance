using UnityEngine;

namespace NightMaintenance
{
    // Sort the recycling, hands-on: a crate of rubbish between two bins, against the alley wall by the dumpster.
    // Drag each item into TRASH (left) or RECYCLING (right), or press A / D.
    // Cans, bottles, paper and jugs are recycling; the rest is trash. A wrong bin is the mistake (glass smashes).
    public class MgTrash : Minigame3D
    {
        static readonly (string name, bool recycle, Color col, PrimitiveType shape, Vector3 size)[] ITEMS =
        {
            ("soda can", true, new Color(.8f, .15f, .15f), PrimitiveType.Cylinder, new Vector3(.065f, .06f, .065f)),
            ("glass bottle", true, new Color(.3f, .7f, .4f), PrimitiveType.Capsule, new Vector3(.07f, .12f, .07f)),
            ("newspaper", true, new Color(.85f, .85f, .8f), PrimitiveType.Cube, new Vector3(.2f, .03f, .14f)),
            ("milk jug", true, new Color(.95f, .95f, 1f), PrimitiveType.Cube, new Vector3(.1f, .16f, .1f)),
            ("pizza crusts", false, new Color(.85f, .62f, .32f), PrimitiveType.Capsule, new Vector3(.05f, .07f, .05f)),
            ("chewed gum", false, new Color(1f, .5f, .75f), PrimitiveType.Sphere, new Vector3(.05f, .04f, .05f)),
            ("greasy napkin", false, new Color(.9f, .85f, .6f), PrimitiveType.Cube, new Vector3(.12f, .01f, .12f)),
            ("broken toy", false, new Color(.5f, .4f, .8f), PrimitiveType.Cube, new Vector3(.08f, .08f, .08f)),
            ("party hat", false, new Color(.2f, .6f, .9f), PrimitiveType.Cylinder, new Vector3(.08f, .07f, .08f)),
        };
        const int ID_ITEM = 1, ID_TRASH = 2, ID_RECYCLE = 3;
        static readonly Vector3 CRATE = new Vector3(0, 0.72f, -0.15f), BIN_T = new Vector3(0.5f, 0, -0.15f), BIN_R = new Vector3(-0.5f, 0, -0.15f);   // +x is YOUR left (the frame faces you)

        int[] queue; int idx; bool dragging; float flyT; int flyDir;
        GameObject item; TextMesh itemLabel; Transform itemTf;

        public override string Title => "SORT THE TRASH";
        public override float Progress => queue == null ? 0 : (float)idx / queue.Length;
        public override Vector3 FocusLocal => new Vector3(0, 0.55f, -0.15f);
        protected override Vector3 ViewDirLocal => new Vector3(0, 0.55f, 1f);
        public override float ViewDist => 1.45f;
        public override Vector3 AimPoint(Ray ray) => World(PanelPoint(ray, -0.1f));

        protected override void Setup()
        {
            queue = new int[RI(6, 8)];
            for (int i = 0; i < queue.Length; i++) queue[i] = RI(0, ITEMS.Length - 1);
            status = "Drag each item into a bin. Cans, bottles, paper and jugs: RECYCLING. The rest: TRASH. (or A / D)";
        }

        protected override void BuildParts()
        {
            Prim(PrimitiveType.Cube, T, new Vector3(0, 0.35f, -0.15f), new Vector3(0.36f, 0.7f, 0.3f), new Color(.45f, .33f, .2f));   // the crate
            var bt = Prim(PrimitiveType.Cylinder, T, BIN_T + new Vector3(0, 0.3f, 0), new Vector3(0.36f, 0.3f, 0.36f), new Color(.12f, .12f, .13f));
            var br = Prim(PrimitiveType.Cylinder, T, BIN_R + new Vector3(0, 0.3f, 0), new Vector3(0.36f, 0.3f, 0.36f), new Color(.12f, .3f, .55f));
            Prim(PrimitiveType.Cylinder, T, BIN_T + new Vector3(0, 0.601f, 0), new Vector3(0.3f, 0.002f, 0.3f), new Color(.02f, .02f, .02f));
            Prim(PrimitiveType.Cylinder, T, BIN_R + new Vector3(0, 0.601f, 0), new Vector3(0.3f, 0.002f, 0.3f), new Color(.02f, .02f, .02f));
            AddPart(bt.transform, ID_TRASH, 1f); AddPart(br.transform, ID_RECYCLE, 1f);
            Label(T, BIN_T + new Vector3(0, 0.4f, 0.185f), "TRASH  (A)", 0.04f, Color.white);
            Label(T, BIN_R + new Vector3(0, 0.4f, 0.185f), "RECYCLING  (D)", 0.04f, Color.white);
            itemLabel = Label(T, CRATE + new Vector3(0, 0.2f, 0), "", 0.035f, new Color(1f, .9f, .5f));
            MakeItem();
        }

        void MakeItem()
        {
            if (item != null) Object.Destroy(item);
            item = null; itemTf = null;
            if (queue == null || idx >= queue.Length) { itemLabel.text = ""; return; }
            var it = ITEMS[queue[idx]];
            item = Prim(it.shape, T, CRATE + new Vector3(0, it.size.y, 0), it.size, it.col);
            itemTf = item.transform;
            AddPart(itemTf, ID_ITEM, 1.6f);
            itemLabel.text = it.name;
            dragging = false; flyT = 0;
        }

        protected override void Step(float dt, MgInput i)
        {
            if (flyT > 0) { flyT -= dt; if (flyT <= 0) { idx++; if (idx >= queue.Length) { status = "All sorted"; Sfx(DoneSfx); Finish(score); } MakeItem(); } return; }
            if (itemTf == null) return;
            bool keyT = Key(UnityEngine.InputSystem.Key.A), keyR = Key(UnityEngine.InputSystem.Key.D);
            if (keyT || keyR) { Sort(keyR); return; }
            if (i.pressed && !dragging && (i.hit == ID_TRASH || i.hit == ID_RECYCLE)) { Sort(i.hit == ID_RECYCLE); return; }
            if (i.pressed && i.hit == ID_ITEM) dragging = true;

            if (!dragging) return;
            var lp = PanelPoint(i.ray, -0.15f);
            lp.y = Mathf.Max(lp.y, 0.2f);
            itemTf.localPosition = lp;
            if (i.released || !i.down)
            {
                dragging = false;
                if (lp.x > 0.28f) Sort(false);
                else if (lp.x < -0.28f) Sort(true);
                else itemTf.localPosition = CRATE + new Vector3(0, ITEMS[queue[idx]].size.y, 0);
            }
        }

        static bool Key(UnityEngine.InputSystem.Key k) => UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current[k].wasPressedThisFrame;

        void Sort(bool recycle)
        {
            var it = ITEMS[queue[idx]];
            if (it.recycle != recycle) { Sfx(ZapSfx); Mistake(it.recycle ? "CRASH! The " + it.name + " goes in RECYCLING." : "That " + it.name + " isn't recyclable!"); }
            else Sfx(ClickSfx, .6f);
            flyDir = recycle ? 1 : -1; flyT = .35f; dragging = false;
        }

        public override void Animate(float dt)
        {
            if (itemTf == null || flyT <= 0) return;
            float u = 1 - flyT / .35f;
            var bin = (flyDir > 0 ? BIN_R : BIN_T) + new Vector3(0, 0.62f, 0);
            itemTf.localPosition = Vector3.Lerp(itemTf.localPosition, u < .6f ? bin + new Vector3(0, 0.15f, 0) : bin - new Vector3(0, 0.3f, 0), Mathf.Min(1, dt * 14));
        }

        protected override void ApplyProgress(float p)
        {
            int k = Mathf.Clamp(Mathf.RoundToInt(p * queue.Length), 0, queue.Length);
            flyT = 0;
            if (k != idx || item == null) { idx = k; MakeItem(); }
        }

        public override void Draw(MgGfx g) { }
    }
}
