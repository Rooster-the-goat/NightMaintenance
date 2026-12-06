using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NightMaintenance
{
    // The office TV. The monitor in front of the guard chair shows one camera live, and everyone in the office sees
    // the same picture. A physical map of the building lies on the desk with a little button for each camera. Anyone
    // in the office can aim at a button and click it to switch the TV. From the chair, aim at the TV and click (or press
    // C) to watch it full screen. Switching cameras there switches the TV too.
    public partial class NMGame
    {
        public const int TOOL_TV = 9;          // PlayerState.toolKind: put camera toolRoom on the office TV
        const float TV_FPS = 10f;              // the TV's picture updates this often (CCTV-style, and cheap)
        [System.NonSerialized] public int tvCam;   // the camera on the TV (the host's, sent to everyone)
        Camera tvCamera; RenderTexture tvRT; Renderer tvScreen; TextMesh tvLabel; Transform tvPanel;
        readonly List<Transform> tvButtons = new List<Transform>();
        readonly List<Renderer> tvButtonR = new List<Renderer>();
        Material tvOff, tvOn; float tvT; int tvShown = -1, tvSentFrom = -1; bool tvTried;

        static bool Clicked => Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;

        void InitTv()
        {
            if (levelRoot == null) return;
            foreach (var t in levelRoot.GetComponentsInChildren<Transform>(true)) if (t.name == "TV screen") { tvScreen = t.GetComponent<Renderer>(); break; }
            if (tvScreen == null) return;
            // the picture: a small render texture, drawn by our own camera a few times a second
            tvRT = new RenderTexture(320, 200, 16) { name = "Office TV", filterMode = FilterMode.Point };
            tvCamera = new GameObject("Office TV camera").AddComponent<Camera>();
            tvCamera.transform.SetParent(transform, false);
            tvCamera.targetTexture = tvRT; tvCamera.fieldOfView = 80f; tvCamera.nearClipPlane = 0.05f; tvCamera.depth = -10; tvCamera.enabled = false;
            bool srp = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline != null;
            var sh = srp ? Shader.Find("Universal Render Pipeline/Unlit") : null; if (sh == null) sh = Shader.Find("Unlit/Texture");
            var m = new Material(sh); m.mainTexture = tvRT; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", tvRT);
            m.color = new Color(.85f, 1f, .9f); if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", new Color(.85f, 1f, .9f));
            tvScreen.sharedMaterial = m;
            // the chair sees the cube's back face, where Unity's cube UVs run upside down: turn the screen half a turn
            // about its own facing axis so the picture reads the right way up (the box looks the same either way)
            tvScreen.transform.localRotation *= Quaternion.Euler(0, 0, 180f);
            // a label over the picture: which camera
            var lt = new GameObject("TV label").transform; lt.SetParent(tvScreen.transform.parent, false);
            lt.position = tvScreen.transform.position + Vector3.up * .235f + Vector3.back * .01f;   // on the bezel above the picture
            lt.rotation = Quaternion.LookRotation(Vector3.forward);
            tvLabel = lt.gameObject.AddComponent<TextMesh>();
            var font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (font != null) { tvLabel.font = font; lt.GetComponent<MeshRenderer>().sharedMaterial = font.material; }
            tvLabel.fontSize = 48; tvLabel.characterSize = .006f; tvLabel.anchor = TextAnchor.MiddleCenter; tvLabel.color = new Color(.6f, 1f, .7f);
            BuildTvPanel();
        }

        // the desk map: the building's rooms in miniature on a tilted board, a button at each camera
        void BuildTvPanel()
        {
            float minX = 0, maxX = 0, minZ = 0, maxZ = 0;
            foreach (var R in rooms) { minX = Mathf.Min(minX, R.x0); maxX = Mathf.Max(maxX, R.x1); minZ = Mathf.Min(minZ, R.z0); maxZ = Mathf.Max(maxZ, R.z1); }
            const float W = .62f, D = .46f;
            float s = Mathf.Min((W - .04f) / (maxX - minX), (D - .04f) / (maxZ - minZ)), cx = (minX + maxX) / 2, cz = (minZ + maxZ) / 2;
            tvPanel = Group("Camera map", new Vector3(0, .87f, -.45f), levelRoot);   // raised so the tilted board's front edge clears the desk top (.77)
            tvPanel.localRotation = Quaternion.Euler(-18f, 0, 0);   // tilted up towards the chair
            Box(Vector3.zero, new Vector3(W, .02f, D), new Color(.1f, .1f, .11f), false, tvPanel);
            Box(new Vector3(0, .0105f, 0), new Vector3(W - .02f, .001f, D - .02f), new Color(.05f, .12f, .08f), false, tvPanel);
            Vector3 L(float x, float z, float y) => new Vector3((x - cx) * s, y, (z - cz) * s);
            foreach (var R in rooms)
                Box(L((R.x0 + R.x1) / 2, (R.z0 + R.z1) / 2, .012f), new Vector3((R.x1 - R.x0) * s - .002f, .002f, (R.z1 - R.z0) * s - .002f),
                    rooms.IndexOf(R) == officeRoom ? new Color(.45f, .35f, .15f) : new Color(.18f, .32f, .22f), false, tvPanel);
            tvOff = Mat(new Color(.55f, .08f, .06f), true); tvOn = Mat(new Color(1f, .85f, .25f), true);
            tvButtons.Clear(); tvButtonR.Clear();
            for (int c = 0; c < CamCount; c++)
            {
                var R = rooms[CamRoom(c)];
                CamPose(c, out var eye, out _);
                var b = Box(L(Mathf.Clamp(eye.x, R.x0 + 1, R.x1 - 1), Mathf.Clamp(eye.z, R.z0 + 1, R.z1 - 1), .018f), new Vector3(.022f, .006f, .022f), Color.red, false, tvPanel, PrimitiveType.Cylinder, true);
                b.name = "Camera button " + (c + 1);
                tvButtons.Add(b.transform); tvButtonR.Add(b.GetComponent<Renderer>());
            }
            tvShown = -1;
        }

        // (every frame) draw the TV's picture now and then, and light the button of the camera it shows
        void TvUpdate(float dt)
        {
            if (tvScreen == null) { if (!tvTried && levelRoot != null) { tvTried = true; InitTv(); } if (tvScreen == null) return; }
            tvCam = Mathf.Clamp(tvCam, 0, Mathf.Max(0, CamCount - 1));
            if (tvShown != tvCam)
            {
                tvShown = tvCam;
                for (int i = 0; i < tvButtonR.Count; i++) tvButtonR[i].sharedMaterial = i == tvCam ? tvOn : tvOff;
                if (tvLabel != null) tvLabel.text = "CAM " + (tvCam + 1).ToString("00") + " · " + CamName(tvCam);
            }
            // a camera fault: static on the TV (NMFaults.cs)
            bool down = CamDown(tvCam);
            var tm = tvScreen.sharedMaterial;
            Texture want = down ? (Texture)StaticTex : tvRT;
            if (tm.mainTexture != want) { tm.mainTexture = want; if (tm.HasProperty("_BaseMap")) tm.SetTexture("_BaseMap", want); }
            if (down) { tm.mainTextureOffset = new Vector2(Random.value, Random.value); tvCamera.enabled = false; return; }
            tm.mainTextureOffset = Vector2.zero;
            var me_ = players[me];
            bool watching = phase == Phase.Night && (InOffice(me_.pos) || seatedBy == me) && !(seatedBy == me && me_.camsOpen);
            tvT -= dt;
            if (watching && tvT <= 0)
            {
                tvT = 1f / TV_FPS;
                CamPose(tvCam, out var from, out var rot);
                rot = Quaternion.AngleAxis(Mathf.Sin(Time.time * (2 * Mathf.PI / CAM_PAN_PERIOD) + tvCam * 1.7f) * CAM_PAN_DEG, Vector3.up) * rot;
                tvCamera.transform.SetPositionAndRotation(from, rot);
                tvCamera.enabled = true;    // renders this frame
            }
            else tvCamera.enabled = false;
        }

        // (local) aim at a desk button and click to put that camera on the TV; from the chair, click the TV to go full screen
        void TvAimLocal(PlayerState p, bool seated)
        {
            if (tvPanel == null || phase != Phase.Night || p.camsOpen || p.hidden || p.ko > 0 || !(seated || InOffice(p.pos))) return;
            var o = camTf.position; var f = camTf.forward;
            int best = -1; float bd = .03f;
            for (int i = 0; i < tvButtons.Count; i++)
            {
                var q = tvButtons[i].position - o; float t = Vector3.Dot(q, f);
                if (t < .1f || t > 2.5f) continue;
                float d = (q - f * t).magnitude; if (d < bd) { bd = d; best = i; }
            }
            if (best >= 0)
            {
                prompt = "Click: put CAM " + (best + 1).ToString("00") + " · " + CamName(best) + " on the TV";
                if (Clicked) TvPick(p, best);
                return;
            }
            if (seated)
            {
                var q = tvScreen.transform.position - o; float t = Vector3.Dot(q, f);
                if (t > .1f && t < 2.5f && (q - f * t).magnitude < .3f)
                {
                    prompt = "Click: watch the TV full screen (or C)";
                    if (Clicked && power > 0) TvFullScreen(p);
                }
            }
        }

        // (local, seated) the scroll wheel leans you in on whichever screen you're looking at: the TV, or the vent radar
        // on the right-hand side monitor (NMVents.cs) - so you can read it without going full screen
        float tvFocus, tvFocusTo; bool focusRadar;
        void TvFocusPose()
        {
            float sc = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0;
            if (tvScreen == null || turnedRound || menuOpen) tvFocusTo = 0;
            else if (sc > 0.01f)
            {
                if (tvFocusTo <= 0.001f && tvFocus <= 0.05f)   // starting to lean in: on the screen you're facing
                {
                    bool radarUp = radarRoot != null && radarRoot.gameObject.activeInHierarchy;
                    focusRadar = radarUp && Vector3.Angle(camTf.forward, rC - camTf.position) < Vector3.Angle(camTf.forward, tvScreen.transform.position - camTf.position);
                }
                tvFocusTo = Mathf.Min(1f, tvFocusTo + .34f);
            }
            else if (sc < -0.01f) tvFocusTo = Mathf.Max(0f, tvFocusTo - .34f);
            if (focusRadar && (radarRoot == null || !radarRoot.gameObject.activeInHierarchy)) tvFocusTo = 0;
            tvFocus = Mathf.MoveTowards(tvFocus, tvFocusTo, Time.deltaTime * 2.5f);
            if (tvFocus <= 0.001f || tvScreen == null) return;
            Vector3 scr, eye;
            if (focusRadar) { scr = rC; eye = rC + rN * .5f; }   // square on to the radar, close enough to read the room names
            else
            {
                scr = tvScreen.transform.position;
                var toChair = camTf.position - scr; toChair.y = 0;
                eye = scr + toChair.normalized * .62f;   // about arm's length from the picture, square on
            }
            float k = Mathf.SmoothStep(0, 1, tvFocus);
            camTf.position = Vector3.Lerp(camTf.position, eye, k);
            camTf.rotation = Quaternion.Slerp(camTf.rotation, Quaternion.LookRotation(scr - eye), k);
            cam.fieldOfView = Mathf.Lerp(72f, focusRadar ? 46f : 50f, k);
        }

        void TvPick(PlayerState p, int c) { p.cTool++; p.toolKind = TOOL_TV; p.toolRoom = c; }
        void TvFullScreen(PlayerState p) { p.camsOpen = true; camIndex = tvCam; tvSentFrom = camIndex; }

        // (local, full screen) when you switch cameras, the TV follows
        void TvFollowFullScreen(PlayerState p)
        {
            if (camIndex == tvSentFrom) return;
            tvSentFrom = camIndex;
            if (camIndex < CamCount) TvPick(p, camIndex);
        }
    }
}
