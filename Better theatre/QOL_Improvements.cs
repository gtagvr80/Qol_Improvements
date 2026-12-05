#region Usings
using UnityEngine;
using MelonLoader;
using Il2CppInterop.Runtime.Injection;
using Il2Cpp;
using Il2CppFishNet.Transporting.Relay;
using Il2CppSystem.Collections.Generic;
using System.Collections;
using System;
using HarmonyLib;
using System.Runtime.InteropServices;
using Il2CppCodeStage.AntiCheat.Storage;
using Il2CppInControl.mod;
using System.Diagnostics;
#endregion

[assembly: MelonInfo(typeof(QOL_Improvements.Mod), "QOL Improvements", "1.0", "Krum20")]
[assembly: MelonGame("ZeoWorks", "Slendytubbies 3")]
namespace QOL_Improvements
{
    public class Mod : MelonMod
    {
        public static bool RawTheatreMovement;
        public static LobbyMenu menu;
        public static string GameMode;
        MelonPreferences_Category Settings;
        public static MelonPreferences_Entry<bool> MouseLookPatch;
        MelonPreferences_Entry<bool> FilterRooms;
        public static MelonPreferences_Entry<bool> HqTheatre;

        #region Methods
        public override void OnInitializeMelon()
        {
            ClassInjector.RegisterTypeInIl2Cpp<BetterFlyCam>();
            ClassInjector.RegisterTypeInIl2Cpp<TheatreWeaponManager>();

            // Setup our Prefs
            Settings = MelonPreferences.CreateCategory("Settings");

            Settings.SetFilePath("UserData/QOL_Improvements.cfg", true);

            MouseLookPatch = Settings.CreateEntry("MouseLook fix (fixes fps dependant sensitivity)", true);
            FilterRooms = Settings.CreateEntry("Filter Bot/Spam Rooms", true);
            HqTheatre = Settings.CreateEntry("High quality theatre recordings (file size may be large)", false);

            Settings.SaveToFile();
        }

        public override void OnLateUpdate()
        {
            if (menu != null && menu.DJMGNMBLJIN != null && FilterRooms.Value)
            {
                List<RelayRoomInfo> filteredRooms = new();

                foreach (RelayRoomInfo room in menu.DJMGNMBLJIN)
                {
                    // So currently we remove spam rooms if the maxplayers is 1 or less
                    // Or if the room name is longer than 20 characters (aka max characters you can type in a room name by default)
                    if (room.MaxPlayers <= 1 || room.Name.Length > 20)
                        continue;
                    
                    filteredRooms.Add(room);
                }

                menu.DJMGNMBLJIN = filteredRooms;
            }
        }
        #endregion
    }

    #region Harmony Patches
    [HarmonyPatch(typeof(FPSMouseLook), nameof(FPSMouseLook.Awake))] // We are doing this in FPSMouseLook because (atleast for me) it attaches itself to the wrong object if i try from other components to do same
    public class AddBetterFlyCam
    {
        static void Postfix(FPSMouseLook __instance)
        {
            if (__instance.TryGetComponent<FlyCamController>(out _) && !__instance.gameObject.TryGetComponent<BetterFlyCam>(out _))
                    __instance.gameObject.AddComponent<BetterFlyCam>();
        }
    }

    [HarmonyPatch(typeof(LobbyMenu), nameof(LobbyMenu.Start))]
    public class LobbyMenuPatch
    {
        static void Postfix(LobbyMenu __instance) => Mod.menu = __instance;
    }

    [HarmonyPatch(typeof(RoomMultiplayerMenu), nameof(RoomMultiplayerMenu.Start))] // This gets our gamemode that we are currently in
    public class RMMGetGM
    {
        static void Postfix(RoomMultiplayerMenu __instance) => Mod.GameMode = __instance.ODNOFFHMMLD;
    }

    [HarmonyPatch(typeof(WaitForDestroy), nameof(WaitForDestroy.Awake))] // This patch prevents people from crashing you by deleting all projectiles if it finds more than 1000 of em
    public class CrashPatch
    {
        static void Postfix(WaitForDestroy __instance)
        {
            WaitForDestroy[] d = UnityEngine.Object.FindObjectsOfType<WaitForDestroy>();

            if (d.Length > 1000)
            {
                foreach (WaitForDestroy obj in d)
                    if (obj != __instance)
                        UnityEngine.Object.Destroy(obj);
                
                UnityEngine.Object.Destroy(__instance.gameObject);
            }
        }
    }

    [HarmonyPatch(typeof(TheatreObject), nameof(TheatreObject.PJIBNIMGMAC))] // So uhm doesnt delete TheatreObject on removing which can become an issue for long sessions so this fixes this (this is experimental and it may not work)
    public class DestroyTheatreObjProperly
    {
        static void Postfix(TheatreObject __instance) => UnityEngine.Object.Destroy(__instance.gameObject);
    }

    [HarmonyPatch(typeof(TheatreObject), nameof(TheatreObject.KGAEGIMBDJF))] // This is so the shot goes to the WeaponScript too
    public class TMShootPatch
    {
        static void Postfix(TheatreObject __instance) => TheatreWeaponManager.instance?.Shoot(__instance);
    }

    [HarmonyPatch(typeof(TheatreObject), nameof(TheatreObject.Update))] // With this patch we enable the custard model, if not visible and if we have chosen raw theatre, then we snap our theatreobject straight to their position and rotation without interpolation
    public class TO_Patch
    {
        static void Postfix(TheatreObject __instance)
        {
            if (Mod.RawTheatreMovement)
            {
                Vector3 pos = new((float)__instance.BPOOIBJAKDF?.JJEKAJBIDDI?.p.x, (float)__instance.BPOOIBJAKDF?.JJEKAJBIDDI?.p.y, (float)__instance.BPOOIBJAKDF?.JJEKAJBIDDI?.p.z);
                __instance.transform.position = pos;

                Vector3 rot = new(0, (float)__instance.BPOOIBJAKDF?.JJEKAJBIDDI?.r.y, (float)__instance.BPOOIBJAKDF?.JJEKAJBIDDI?.r.z);
                __instance.transform.eulerAngles = rot;
            }

            Transform t = __instance.transform.Find("Custard(Clone)");
            t?.gameObject.SetActive(true);
        }
    }

    [HarmonyPatch(typeof(WeaponScript), nameof(WeaponScript.Update))] // This will make the weaponscript from detecting inputs while in theatre
    public class WsPatch
    {
        static bool Prefix(WeaponScript __instance)
        {
            return Mod.GameMode != "THR";
        }
    }

    #region Patches made by ai
    [HarmonyPatch(typeof(FPSMouseLook), nameof(FPSMouseLook.Update))]
    public class FPSMouseLookPatch
    {
        #region Variables
        const float SingleAxisScale = 1f / 60f;

        // FPSMouseLook offsets
        const int OFF_AXES = 0x20, OFF_SENS = 0x24, OFF_AIM_SENS = 0x28;
        const int OFF_SENS_X = 0x2C, OFF_SENS_Y = 0x30;
        const int OFF_MIN_Y = 0x34, OFF_MAX_Y = 0x38, OFF_ROT_Y = 0x3C;
        const int OFF_FLYCAM = 0x40, OFF_WEAPMGR = 0x48, OFF_WEAPSCRIPT = 0x50;
        const int OFF_CUR_SENS = 0x58, OFF_MULT_X = 0x5C, OFF_MULT_Y = 0x60, OFF_TIMER = 0x6C;
        // WeaponManager / WeaponScript offsets
        const int OFF_MGR_SELECTED = 0x28, OFF_AIMED = 0x31;
        #endregion

        static float ReadF(IntPtr p, int off) =>
            BitConverter.Int32BitsToSingle(Marshal.ReadInt32(p, off));
        static void WriteF(IntPtr p, int off, float v) =>
            Marshal.WriteInt32(p, off, BitConverter.SingleToInt32Bits(v));

        [HarmonyPrefix]
        public static bool Prefix(FPSMouseLook __instance)
        {
            if (!Mod.MouseLookPatch.Value)
                return true;

            IntPtr p = __instance.Pointer;

            // Flycam: let the original run (it has WASD/QE movement)
            if (Marshal.ReadByte(p, OFF_FLYCAM) != 0) return true;

            // 1. Once-per-second sensitivity refresh from ObscuredPrefs
            float timer = ReadF(p, OFF_TIMER) + Time.deltaTime;
            if (timer > 1f)
            {
                int v = ObscuredPrefs.GetInt("Mouse", 0);
                float mult = v == 0 ? 2f : (v < 0 ? 1.5f : v + 1f);
                timer = 0f;
                WriteF(p, OFF_MULT_X, mult);
                WriteF(p, OFF_MULT_Y, mult);
            }
            WriteF(p, OFF_TIMER, timer);

            // 2. Pause check, then the "Menu" tag check
            if (Time.timeScale < 0.01f) return false;
            if (GameObject.FindGameObjectWithTag("Menu") != null) return false;

            // 3. Look logic: stock FPS Kit, no deltaTime in any mode
            float mouseX = cInput.GetAxis("Mouse X", 1f);
            float mouseY = cInput.GetAxis("Mouse Y", 1f);
            int axes = Marshal.ReadInt32(p, OFF_AXES);

            float sx = ReadF(p, OFF_SENS_X);
            float sy = ReadF(p, OFF_SENS_Y);
            if (axes != 0)
            {
                sx *= SingleAxisScale;
                sy *= SingleAxisScale;
            }

            float minY = ReadF(p, OFF_MIN_Y), maxY = ReadF(p, OFF_MAX_Y);
            float rotY = ReadF(p, OFF_ROT_Y);
            Transform t = __instance.transform;

            if (axes == 0)          // MouseXAndY
            {
                float rotX = t.localEulerAngles.y + mouseX * sx;
                rotY = Mathf.Clamp(rotY + mouseY * sy, minY, maxY);
                WriteF(p, OFF_ROT_Y, rotY);
                t.localEulerAngles = new Vector3(-rotY, rotX, 0f);
            }
            else if (axes == 1)     // MouseX only
            {
                t.Rotate(0f, mouseX * sx, 0f, Space.Self);
            }
            else                    // MouseY only
            {
                rotY = Mathf.Clamp(rotY + mouseY * sy, minY, maxY);
                WriteF(p, OFF_ROT_Y, rotY);
                t.localEulerAngles = new Vector3(-rotY, t.localEulerAngles.y, 0f);
            }

            // 4. Weapon lookup (cached at +0x50 like the original)
            WeaponScript weapScript = null;
            IntPtr mgrPtr = Marshal.ReadIntPtr(p, OFF_WEAPMGR);
            if (mgrPtr != IntPtr.Zero && new WeaponManager(mgrPtr) != null)
            {
                IntPtr selPtr = Marshal.ReadIntPtr(mgrPtr, OFF_MGR_SELECTED);
                WeaponScript sel = selPtr == IntPtr.Zero ? null : new WeaponScript(selPtr);
                if (sel != null)
                {
                    IntPtr cachedPtr = Marshal.ReadIntPtr(p, OFF_WEAPSCRIPT);
                    WeaponScript cached = cachedPtr == IntPtr.Zero ? null : new WeaponScript(cachedPtr);
                    weapScript = cached != null ? cached : sel.GetComponent<WeaponScript>();
                }
            }
            Marshal.WriteIntPtr(p, OFF_WEAPSCRIPT,
                weapScript != null ? weapScript.Pointer : IntPtr.Zero);

            // 5. Aim sensitivity (writes the real, unscaled values back to the game)
            float cur = ReadF(p, OFF_SENS);
            if (weapScript != null
                && Marshal.ReadByte(weapScript.Pointer, OFF_AIMED) != 0
                && weapScript.name != "Camera")
                cur = ReadF(p, OFF_AIM_SENS);

            WriteF(p, OFF_CUR_SENS, cur);
            WriteF(p, OFF_SENS_X, ReadF(p, OFF_MULT_X) * cur);
            WriteF(p, OFF_SENS_Y, ReadF(p, OFF_MULT_Y) * cur);

            return false; // skip the original Update
        }
    }

    [HarmonyPatch(typeof(TheatreMode), nameof(TheatreMode.FELMFGOHALO))]
    static class RecordPatch
    {
        const int   MaxPerTick = 512;
        const float BudgetMs   = 2.0f;
        static bool busy;
        static Action<TheatreMode> orig;

        static void Postfix(TheatreMode __instance)
        {
            if (!Mod.HqTheatre.Value || busy) return;
            busy = true;
            try
            {
                orig ??= (Action<TheatreMode>)AccessTools.Method(typeof(TheatreMode), nameof(TheatreMode.FELMFGOHALO))
                    .CreateDelegate(typeof(Action<TheatreMode>));
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < MaxPerTick; i++)
                {
                    orig(__instance); // each call advances the cursor to the next object
                    if ((Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency > BudgetMs) break;
                }
            }
            finally { busy = false; }
        }
    }
    #endregion
    #endregion

    #region Custom Classes/Components
    public class TheatreWeaponManager(IntPtr ptr) : MonoBehaviour(ptr) // This is so weapons and weapon actions and general actions from the TPS model get transfered to FPS model
    {
        public static TheatreWeaponManager instance;

        public WeaponScript[] weapons;
        public WeaponScript curWeapon;
        public PlayerNetworkController pnc;
        public FPScontroller FPSc;

        void Awake()
        {
            if (TryGetComponent<WeaponManager>(out var a))
                Destroy(a);

            pnc = GetComponentInParent<PlayerNetworkController>();
            if (pnc != null && pnc.TryGetComponent<FPScontroller>(out var b))
                FPSc = b;

            FPSc?.enabled = false;
            weapons = GetComponentsInChildren<WeaponScript>(true);

            if (weapons != null)
                foreach (WeaponScript weapon in weapons)
                    weapon.gameObject.SetActive(false);
        }

        void OnDestroy() => instance = null;

        void OnEnable() => instance = this;

        void Update()
        {
            FPSc.JJCOFCDEKPA.velocity = Vector3.zero;

            if (pnc == null || weapons == null)
                return;

            foreach (WeaponScript weapon in weapons)
            {
                if (pnc.FKCEEKCNLID.Contains(weapon.name))
                {
                    weapon.gameObject.SetActive(true);
                    curWeapon = weapon;
                }
                else
                    weapon.gameObject.SetActive(false);
            }

            FPSc.IOJNJNMOECL  = true; 

            if (pnc != null && pnc.FEPIAJMMNCG.Contains("Walk")) // Walking
            {
                FPSc?.AHPOPHPAFHK = true; // Is walking
                FPSc?.NONLFECNELC = false; // Is running
            }
            else if (pnc != null && pnc.FEPIAJMMNCG.Contains("Run")) // Running
            {
                FPSc?.AHPOPHPAFHK = false; // Is walking
                FPSc?.NONLFECNELC = true; // Is running
            }
            else // Idle
            {
                FPSc?.AHPOPHPAFHK = false; // Is walking
                FPSc?.NONLFECNELC = false; // Is running
            }

            FPSc?.KDNCHLEKJGO = pnc != null && pnc.FEPIAJMMNCG.Contains("Crouch"); // Crouched
        }

        public void Shoot(TheatreObject TO)
        {
            if (GetComponentInParent<TheatreObject>() == TO && curWeapon != null)
                switch (curWeapon.OGLBFNLCNPP)
                {
                    // case WeaponScript.GLACOIIJGBA.KNIFE:
                    // Currently idk how to patch the knife hit so yeah you can give idea for how to
                    // break;
                    case WeaponScript.GLACOIIJGBA.MACHINE_GUN:
                    curWeapon.LJJGKJNOPDC.bulletsLeft = 10;
                    curWeapon.NOJPDOKGDLC();
                    break;
                    case WeaponScript.GLACOIIJGBA.SHOTGUN:
                    curWeapon.CKGFDDNOBAC.bulletsLeft = 10;
                    curWeapon.CDNMDKIACKI();
                    break;
                    case WeaponScript.GLACOIIJGBA.GRENADE_LAUNCHER:
                    curWeapon.HABEGOINILE.ammoCountNow = 10;
                    curWeapon.HMMDCOOJEEA();
                    break;
                }
        }
    }

    public class BetterFlyCam(IntPtr ptr) : MonoBehaviour(ptr)
    {
        #region Variables
        public Vector3 RotationOffset = new(-90, 0, 90);
        public float UpOffset = 0.5f;
        Transform Target;
        Transform TargetSpine;
        Transform TargetCamController;
        Transform TargetCamera;
        List<Transform> Currents = new();
        Transform[] T;
        FlyCamController flyCam;
        List<Transform> Options = new();
        Vector2 scrollCreate = Vector2.zero;
        FPSMouseLook mouseLook;
        bool IsWatching = false;
        bool Open = false;
        bool UseBackup = false;
        int Backup = 0;
        bool hidden = false;
        bool IncludeFlyCam = true;
        bool IncludeEnemy = false;

        System.Collections.Generic.List<Renderer> PMRenderers = new();
        #endregion

        void Start()
        {
            mouseLook = GetComponent<FPSMouseLook>();
            flyCam = GetComponent<FlyCamController>();

            transform.Find("filmcamera_black").gameObject.SetActive(false);

            MelonCoroutines.Start(ScanForTargets());
        }

        void Update()
        {
            #region Make keys do smth
            if (Input.GetKeyDown(KeyCode.P))
                IsWatching = !IsWatching;
            if (Input.GetKeyDown(KeyCode.O))
                Open = !Open;

            #region Scrolling through targets
            float scroll = Input.mouseScrollDelta.y;
            if (scroll > 0) ScrollToTarget(-1);
            else if (scroll < 0) ScrollToTarget(1);
            #endregion

            #endregion

            #region Main logic
            if (IsWatching)
            {
                if (Target != null)
                {
                    if (TargetCamController != null)
                        TargetCamController.gameObject.SetActive(true);

                    mouseLook.enabled = false;
                    flyCam.enabled = false;

                    if (TargetSpine != null)
                    {
                        transform.rotation = Target.root.name == "Ragdoll"
                            ? TargetSpine.rotation * Quaternion.Euler(RotationOffset)
                            : Quaternion.Euler(-TargetSpine.localEulerAngles.z + 10, Target.eulerAngles.y, 0f) * Quaternion.identity;

                        if (TargetCamera != null)
                            TargetCamera.eulerAngles = new(-TargetSpine.localEulerAngles.z + 10, TargetCamera.eulerAngles.y);
                    }
                    else
                        transform.rotation = Quaternion.Inverse(Target.rotation);

                    Vector3 pos = Target.root.name != "Ragdoll" ? Target.position : TargetSpine.position;
                    pos += Target.root.name != "Ragdoll"
                            ? Vector3.up * 1.9f
                            : transform.up * UpOffset;
                    
                    transform.position = pos;

                    if (!hidden)
                    {
                        hidden = true;

                        if (Target.name == "PLAYER_MODEL" && Target.root.name != "Ragdoll")
                        {
                            foreach (Renderer r in Target.GetComponentsInChildren<Renderer>(true))
                                if (r.enabled)
                                {
                                    r.enabled = false;
                                    PMRenderers.Add(r);
                                }
                        }
                        else if (Target.name == "Ragdoll")
                        {
                            foreach (Renderer r in Target.GetComponentsInChildren<Renderer>(true))
                                if (!r.enabled)
                                    PMRenderers.Remove(r);

                            foreach (Renderer r in TargetSpine.GetComponentsInChildren<Renderer>(true))
                                if (r.enabled)
                                {
                                    r.enabled = false;
                                    PMRenderers.Add(r);
                                }
                        }
                    }
                }

                if (Target == null || !Options.Contains(Target))
                {
                    if (Options.Count == 0)
                        IsWatching = false;
                    else if (!UseBackup)
                        SetTarget(Options[Mathf.Clamp(Backup, 0, Options.Count - 1)]);
                }
                else
                    Backup = Options.IndexOf(Target);
            }
            else
            {
                if (TargetCamController != null)
                    TargetCamController.gameObject.SetActive(false);

                mouseLook.enabled = true;
                flyCam.enabled = true;
                Clear();
            }
            #endregion            
        }

        void SetTarget(Transform t)
        {
            if (TargetCamController != null)
                TargetCamController.gameObject.SetActive(false);

            Target = t;
            TargetSpine = t != null
                ? t.root.name != "Ragdoll" ? t.Find("Bip001/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1") : t.Find("Bip001/Bip001 Pelvis/Bip001 Spine/Bip001 Spine1/Bip001 Spine2/Bip001 Spine3/Bip001 Neck/Bip001 Head")
                : null;
            TargetCamController = t.root.Find("NetworkPlayer2(Clone)") ?? t.root.Find("You");

            if (TargetCamController != null)
                TargetCamera = TargetCamController.Find("LookObject");

            if (TargetCamController != null && TargetCamController.TryGetComponent<FPSMouseLook>(out var a))
                a.enabled = false;

            if (TargetCamera != null && TargetCamera.TryGetComponent<FPSMouseLook>(out var b))
                b.enabled = false;
            
            if (TargetCamController != null && TargetCamController.TryGetComponent<FPSinput>(out var d))
                d.enabled = false;
            
            if (TargetCamController != null && TargetCamController.TryGetComponent<FPSSoundController>(out var e))
                e.enabled = false;

            WeaponManager WM = TargetCamera.GetComponentInChildren<WeaponManager>();
            TheatreWeaponManager v = null;
            if (TargetCamController.root.TryGetComponent<TheatreObject>(out var f) && WM != null)
                v = WM.gameObject.AddComponent<TheatreWeaponManager>();
            Clear();
        }

        void ScrollToTarget(int dir)
        {
            if (Options.Count == 0) return;

            int i = Target != null ? Options.IndexOf(Target) : -1;
            if (i < 0) i = Backup;

            i = Mathf.Clamp(i + dir, 0, Options.Count - 1);
            Backup = i;
            SetTarget(Options[i]);
        }

        void OnGUI()
        {
            if (!Open) return;

            GUILayout.BeginVertical();
            try
            {
                GUILayout.Label("<b>Controls: </b>\nO - Toggle menu;\nP - Toggle POV through target;\nMouse Scroll - Navigate through targets");
                GUILayout.Label("<b>Settings</b>");

                if (GUILayout.Button("Watch through player POV: " + (!IsWatching ? "Disabled" : "Enabled")))
                    IsWatching = !IsWatching;
                IncludeFlyCam = GUILayout.Toggle(IncludeFlyCam, "Include other flycams in targets list");
                IncludeEnemy = GUILayout.Toggle(IncludeEnemy, "Include enemies in targets list (Experimental)");
                UseBackup = GUILayout.Toggle(UseBackup, "Stay on target index even if doesnt exist on certain index in targets list");
                Mod.RawTheatreMovement = GUILayout.Toggle(Mod.RawTheatreMovement, "Raw Theatre object movement (no interpolation to it)");
                GUILayout.Space(25);

                GUILayout.Label("<b>Targets: </b>");
                scrollCreate = GUILayout.BeginScrollView(scrollCreate, "box", GUILayout.Width(400), GUILayout.Height(400));
                try
                {
                    for (int i = 0; i < Options.Count; i++)
                    {
                        Transform t = Options[i];

                        if (t == null)
                            continue;

                        GUI.color = t == Target ? (IsWatching ? Color.green : Color.red) : Color.white;

                        if (GUILayout.Button(t.root.gameObject.name, GUILayout.Width(200)))
                            SetTarget(t);
                    }
                }
                finally
                {
                    GUI.color = Color.white;
                    GUILayout.EndScrollView();
                }
            }
            finally
            {
                GUILayout.EndVertical();
            }
        }

        void Clear()
        {
            try
            {
                foreach (Renderer r in PMRenderers)
                    r?.enabled = true;
            }
            finally
            {
                PMRenderers.Clear();
                hidden = false;
            }
        }

        IEnumerator ScanForTargets()
        {
            WaitForSeconds wait = new(0.25f); // wait so pc wont go kaboom

            while (true)
            {
                T = FindObjectsByType<Transform>(FindObjectsSortMode.None);

                Options.Clear(); // clear the list
                
                foreach (Transform t in T)
                {
                    // if we get player model
                    if ((t.name == "Ragdoll" || t.name == "PLAYER_MODEL" && t.root.name != "Ragdoll") && !t.TryGetComponent<Camera>(out _) && !Options.Contains(t))
                        Options.Add(t);
                    // if we get another FlyCam
                    else if (IncludeFlyCam && t.TryGetComponent<FlyCamController>(out _) && !t.TryGetComponent<Camera>(out _) && !Options.Contains(t))
                        Options.Add(t);
                    // if its a boss enemy (AI or player controlled)
                    else if (IncludeEnemy && t.root.TryGetComponent<BossBot>(out _) && t.root.name.Contains("(Clone)") && !Options.Contains(t))
                        Options.Add(t);
                }

                yield return wait;
            }
        }
    }
    #endregion
}
