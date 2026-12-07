using System;
using System.Collections.Generic;
using UnityEngine;

namespace NightMaintenance
{
    // Your cast, props and sounds, set in the Inspector. Lives in its own asset (Assets/NightMaintenance/NMCast.asset)
    // so "Rebuild Scene" never touches it: the scene builder only lays out the building and points the game at this asset.
    // Every slot is optional. An empty model slot shows a simple coloured stand-in; an empty sound slot stays silent.
    [CreateAssetMenu(menuName = "Night Maintenance/Cast and Props", fileName = "NMCast")]
    public class NMCast : ScriptableObject
    {
        [Serializable]
        public class Character
        {
            [Tooltip("Set by the code. Don't change it.")] public string id;
            [Tooltip("The name shown in messages and on the map. Empty = the id.")] public string displayName;
            [Tooltip("Your model. It's placed at the animatronic's feet, facing +Z. If it has an Animator, the game sets the float 'Speed' and the bools 'Chase' and 'Attack'.")]
            public GameObject model;
            public Vector3 modelOffset;
            public Vector3 modelRotation;
            public float modelScale = 1f;
            [Tooltip("The looping tell (breathing, ticking, horn...). 3D sound from the animatronic: loudest when it's at the office.")]
            public AudioClip tell;
            [Range(0, 1)] public float tellVolume = 0.8f;
            [Tooltip("Looping footsteps, louder the faster it moves.")] public AudioClip footsteps;
            [Range(0, 1)] public float footstepVolume = 0.6f;
        }

        [Serializable]
        public class Prop
        {
            public string label;
            public GameObject prefab;
            [Tooltip("Unity world position (the office is at the origin; the stage is towards +Z).")] public Vector3 position;
            public Vector3 rotation;
            public Vector3 scale = Vector3.one;
        }

        [Header("Animatronics (ids are fixed; fill in the rest)")]
        public List<Character> characters = new List<Character>();

        [Header("Generator junkers (nights 5 and 6)")]
        public string junkerName = "Junker";
        [Tooltip("One model per colour variant. Junkers cycle through them.")] public GameObject[] junkerVariants = new GameObject[0];
        public float junkerScale = 1f;
        public AudioClip junkerTell;

        [Header("Building sounds")]
        public AudioClip generatorHum;
        [Tooltip("Played now and then while a junker has the generator (drain is doubled).")] public AudioClip generatorSputter;
        public AudioClip cameraFlash;
        public AudioClip blindMove;
        public AudioClip doorMove;
        [Tooltip("Played at a shut door or the shut blind when an animatronic gives up on it.")] public AudioClip bang;

        [Header("Hands-on tasks")]
        [Tooltip("Your hand model for the 3D tasks. It points along its local -Z (towards what you touch), palm down. Empty = a simple glove.")]
        public GameObject handModel;
        [Tooltip("Shown instead of the hand while undoing screws. Tip along local -Z. Empty = a simple screwdriver.")]
        public GameObject screwdriverModel;
        [Tooltip("For the mop task (coming next). Empty = a simple mop.")]
        public GameObject mopModel;
        [Tooltip("A screw coming out, a plug clicking in, a coin pulled, a switch flipped.")] public AudioClip taskClick;
        [Tooltip("A mistake: a zap, a buzzer.")] public AudioClip taskZap;
        [Tooltip("A task finished.")] public AudioClip taskDone;

        [Header("Task tools (F at a night task). Empty = a stand-in. Held in front of the camera, pointing along +Z.")]
        [Tooltip("Repair bench (vs Thump).")] public GameObject prodModel;
        [Tooltip("Arcade repair (vs Honk).")] public GameObject flashBurstModel;
        [Tooltip("Pizza station (vs Rattle).")] public GameObject extinguisherModel;
        [Tooltip("Mopping (vs Drip). Also used for the signs put down on the floor.")] public GameObject wetSignModel;
        [Tooltip("Busing and washing (vs Crank).")] public GameObject plateModel;
        [Tooltip("Scrubbing grime (vs Hum).")] public GameObject lanternModel;
        [Tooltip("Sorting recycling in the alley (vs Mopsy).")] public GameObject floodRemoteModel;

        [Header("Guards (from your Security Guard Studio). Rebuild Scene fills these in from Models/Guard if they're empty")]
        [Tooltip("The male guard .glb with every part in it (the game switches parts on and off). Empty = the old capsule guards.")]
        public GameObject guardMale;
        [Tooltip("The female guard .glb with every part in it.")] public GameObject guardFemale;
        [Tooltip("The studio's printed patches (they read SECURITY).")] public Texture2D guardCapBadge, guardNameTab, guardShieldPatch, guardFlag, guardIdCard, guardBackText;
        [Tooltip("Played when you buy something at the shop computer.")] public AudioClip shopBuy;
        [Tooltip("Played at the time clock when someone clocks in.")] public AudioClip clockIn;

        [Header("The vents (NMVents.cs). The two crawlers' names, models and crawling sounds are in Animatronics: slink, skitter")]
        [Tooltip("The vent radar's beep on each sweep while a crawler is out.")] public AudioClip ventBeep;
        [Tooltip("The office vent door sliding.")] public AudioClip ventDoor;

        [Header("ROLE GEAR (NMRoleGear.cs). Worn over the wardrobe outfit at night. Empty = simple stand-ins. Each sits at its anchor, facing the guard's way")]
        [Tooltip("COOK: on the head (anchor: the top of the head).")] public GameObject cookHat;
        [Tooltip("COOK: on the front (anchor: between the chest and the hips).")] public GameObject cookApron;
        [Tooltip("MAINTENANCE: on the head.")] public GameObject maintHardHat;
        [Tooltip("JANITOR: on the back (anchor: the middle of the back).")] public GameObject janitorBackMop;
        [Tooltip("Nudge the head gear up / down if it floats or sinks into the head (metres).")] public float roleHatLift = 0f;

        [Header("THE KITCHEN (NMRush.cs). The peekers are crank (the doors) and skitter (the ceiling vent): models in Animatronics. Empty = stand-in beeps")]
        [Tooltip("A peeker shows up (a knock, a creak).")] public AudioClip rushKnock;
        [Tooltip("A peeker gets you.")] public AudioClip rushScare;
        [Tooltip("An order served (the bell, a till).")] public AudioClip rushBell;

        [Header("The office dog (NMDog.cs). Empty = a stand-in dog made of simple shapes")]
        [Tooltip("Your dog model (faces +Z, feet at 0). It's shown as it is: the wardrobe's coat and collar colours only tint the stand-in.")] public GameObject dogModel;
        [Tooltip("When it first spots an animatronic at a door or the window.")] public AudioClip dogBark;
        [Tooltip("Low growls while one is still there.")] public AudioClip dogGrowl;
        [Tooltip("Happy panting when it's petted.")] public AudioClip dogPant;

        [Serializable]
        public class SurfaceSlot
        {
            [Tooltip("Your texture (empty = the game's own). It tiles: one repeat every 'tile metres'.")] public Texture2D texture;
            [Tooltip("Its normal map (optional; set its Texture Type to Normal map).")] public Texture2D normalMap;
            [Tooltip("How many metres one repeat of the texture covers.")] public float tileMetres = 2f;
        }

        [Header("SURFACES (NMLook.cs). Empty = the game's own generated texture. Rebuild the scene after changing one")]
        [Tooltip("Most rooms' and the halls' floors.")] public SurfaceSlot floorTiles = new SurfaceSlot();
        [Tooltip("The party room, arcade, ticket booth, VIP lounge, sound booth and party pit.")] public SurfaceSlot carpet = new SurfaceSlot();
        [Tooltip("The stages' floors.")] public SurfaceSlot stageBoards = new SurfaceSlot();
        [Tooltip("The dining area's floor.")] public SurfaceSlot checkerFloor = new SurfaceSlot();
        [Tooltip("The kitchen's floor.")] public SurfaceSlot kitchenTiles = new SurfaceSlot();
        [Tooltip("Most walls.")] public SurfaceSlot plasterWalls = new SurfaceSlot();
        [Tooltip("The restrooms', kitchen's and freezer's walls (and the restrooms' floors).")] public SurfaceSlot wallTiles = new SurfaceSlot();
        [Tooltip("The back alley's walls.")] public SurfaceSlot brick = new SurfaceSlot();
        [Tooltip("The generator room, maintenance hatch, parts & service and the alley's ground.")] public SurfaceSlot concrete = new SurfaceSlot();
        [Tooltip("Every ceiling.")] public SurfaceSlot ceilingTiles = new SurfaceSlot();
        [Tooltip("Brown furniture.")] public SurfaceSlot wood = new SurfaceSlot();
        [Tooltip("Grey furniture.")] public SurfaceSlot metal = new SurfaceSlot();
        [Tooltip("Everything else (a light grime).")] public SurfaceSlot plain = new SurfaceSlot();

        public SurfaceSlot Surface(Surf s)
        {
            switch (s)
            {
                case Surf.Floor: return floorTiles; case Surf.Carpet: return carpet; case Surf.Stage: return stageBoards; case Surf.Checker: return checkerFloor;
                case Surf.Quarry: return kitchenTiles; case Surf.Plaster: return plasterWalls; case Surf.WallTile: return wallTiles; case Surf.Brick: return brick;
                case Surf.Concrete: return concrete; case Surf.Ceiling: return ceilingTiles; case Surf.Wood: return wood; case Surf.Metal: return metal;
            }
            return plain;
        }

        [Header("YOUR MODELS FOR THE GAME'S OWN (empty = the game's). They replace them when the game starts")]
        [Tooltip("Every arcade cabinet. Feet at 0, front facing +Z.")] public GameObject arcadeCabinetModel;
        [Tooltip("The office's three monitor casings. Pivot at the middle of the screen, front facing +Z. The screens themselves stay (the cameras, the radar and the camera fault show on them).")] public GameObject officeMonitorModel;

        [Header("Props placed when the game starts")]

        public List<Prop> props = new List<Prop>();
        [Tooltip("Set by the code: 1 once your props were moved to the new floor plan (Rebuild Scene does it once).")]
        [HideInInspector] public int propsLayout;

        public Character Get(string id)
        {
            foreach (var c in characters) if (c != null && c.id == id) return c;
            return null;
        }

        // adds a slot for every id the code knows about (keeps what you've already filled in)
        public bool EnsureIds(IEnumerable<string> ids)
        {
            bool changed = false;
            foreach (var id in ids)
                if (Get(id) == null) { characters.Add(new Character { id = id }); changed = true; }
            return changed;
        }
    }
}
