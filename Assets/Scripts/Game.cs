using UnityEngine.SceneManagement;
using System.Collections.Generic;
using UnityEngine;

// Game flow: title -> level select -> playing -> won/lost. Owns the trash queue and rocket count.
public class Game : MonoBehaviour
{
    public static Game I;

    [Header("Wiring")]
    public string[] levelScenes;        // Level01..Level30 scene names, in play order (all in Build Settings)
    public GameObject menuBackdrop;     // scene backdrop shown behind the menus
    public Rocket rocketPrefab;         // spare rocket for the rewarded "+1 rocket"
    public Cutscene[] cutscenes;        // the Bin Strike story, each plays once before its level
    public static bool SkipStory;       // bots (AutoPlay, PlayerSim) turn the story off

    [Header("Tuning")]
    public float settleDelay = 0.6f;   // pause after everything lands before deciding win/lose/reload
    public int packSize = 10;
    public int[] packStars = { 0, 15, 40, 50, 70, 90 }; // total stars needed to open each pack (about 55-60% of the stars before it)
    public int coinsPerStar = 10, coinsPerCombo = 5;
    public bool unlockAll;              // testing: every level open (Editor and development builds only, never the release zip)

    [Header("Shop")]
    public Sprite[] rocketSkins;        // 0 = classic, free
    public int[] skinPrices;

    [Header("Ads")]
    public int levelsPerInterstitial = 3;
    public float firstInterstitialAfter = 120f, interstitialGap = 180f; // seconds of session / since the last ad
    public int failsBeforeSkip = 2;

    [Header("Runtime")]
    public GameState State;
    public int LevelIndex;
    public LevelRoot Root;
    public List<Trash> Queue = new List<Trash>(); // waiting in the pile
    public int RocketsLeft, RocketsUsed, Scored, Missed, Combo;
    public Rocket ActiveRocket;
    public int ActiveTrash;
    public int LastStars, LastCoins, MaxCombo, Fails;
    public bool Continued, Doubled;

    public int LevelCount => levelScenes.Length;
    Scene levelScene;

    // Counts the rocket sitting on the pad too, so the HUD doesn't dip when we load it.
    public int TrashLeft => Queue.Count + ActiveTrash + (ActiveRocket ? ActiveRocket.Load.Count : PadLoad);
    public float Fuel01 => ActiveRocket ? ActiveRocket.Fuel01 : 1f;

    int PadLoad => Root != null && Root.Launcher != null && Root.Launcher.HasRocket ? padCount : 0;

    readonly HashSet<Trash> live = new HashSet<Trash>();
    int padCount;
    float settleTimer;

    static readonly Rect MenuBounds = new Rect(-8, -2, 38, 30);

    int levelsSinceAd;
    float lastAdTime = -999f;
    bool readySent;
    int pendingLoads;
    bool titleOver; // the next level to load shows the title over it

    static Vector2 baseGravity;

    void Awake()
    {
        I = this;
        baseGravity = Physics2D.gravity; // project setting (Physics 2D), scaled per level
        Application.targetFrameRate = Application.platform == RuntimePlatform.WebGLPlayer ? -1 : 60; // web: the browser paces frames
        Time.timeScale = 1f;
        LoadBlob(Portal.Load());
    }

    void Start()
    {
        GoToTitle(); // the current level loads behind the title, so one tap starts play
        if (!readySent) { readySent = true; Portal.Message("game_ready"); }
    }

    void Update()
    {
        if (Inp.Pause && (State == GameState.Playing || State == GameState.Paused)) TogglePause();
        if (Inp.Restart && (State == GameState.Playing || State == GameState.Paused || State == GameState.LevelWon || State == GameState.LevelLost))
        {
            Restart();
            return;
        }
        if (State == GameState.Playing) UpdatePlaying();
    }

    void UpdatePlaying()
    {
        if (Root == null || Root.Launcher == null) return;

        // Trash destroyed without reporting back must not block the level forever.
        live.RemoveWhere(t => t == null);
        ActiveTrash = live.Count;

        bool rocketDone = ActiveRocket == null || (Queue.Count == 0 && ActiveRocket.Load.Count == 0);
        bool settled = rocketDone && ActiveTrash == 0 && !Root.Launcher.HasRocket;
        if (!settled) { settleTimer = 0; return; }

        settleTimer += Time.deltaTime;
        if (settleTimer < settleDelay) return;
        settleTimer = 0;

        if (TrashLeft == 0) Win();
        else if (ActiveRocket != null) return; // still flying with trash somewhere
        else if (RocketsLeft <= 0) Lose();
        else
        {
            Root.Launcher.Reload();
            if (CameraRig.I != null) CameraRig.I.FollowNone();
        }
    }

    // ---------- Flow ----------

    // The title sits over a live level: the one in progress (the next one after a win), else the newest unplayed one.
    public void GoToTitle()
    {
        int level = Root == null ? Frontier() : State == GameState.LevelWon ? Mathf.Min(LevelIndex + 1, LevelCount - 1) : LevelIndex;
        if (!IsUnlocked(level)) level = Frontier();
        StartLevel(level);
        titleOver = true; // after StartLevel: if a cutscene runs first, its replay of StartLevel clears this and play starts directly
        if (State == GameState.Playing) State = GameState.Title; // not over a cutscene
    }

    // One tap on the title: play the level underneath.
    public void LeaveTitle()
    {
        if (State != GameState.Title) return;
        if (Root == null) { titleOver = false; return; } // tapped while the level loads: Begin starts play
        State = GameState.Playing;
        Portal.Banner(false);
        if (UI.I != null) UI.I.Banner(Root.levelName);
        Portal.Message("gameplay_started");
    }

    int Frontier()
    {
        for (int i = 0; i < LevelCount; i++) if (IsUnlocked(i) && GetStars(i) == 0) return i;
        return LevelCount - 1;
    }

    public void GoToLevelSelect()
    {
        ShowMenuScene();
        State = GameState.LevelSelect;
        Portal.Banner(true);
    }

    public void StartLevel(int index)
    {
        index = Mathf.Clamp(index, 0, LevelCount - 1);
        titleOver = false;
        if (PlayStory(index, () => StartLevel(index))) return;
        if (index != LevelIndex) Fails = 0;
        LevelIndex = index;
        Portal.Banner(false);

        ClearLevel();
        menuBackdrop.SetActive(false);
        State = GameState.Playing;
        pendingLoads++;
        SceneManager.LoadScene(levelScenes[LevelIndex], LoadSceneMode.Additive); // its LevelRoot calls Begin()
    }

    // Called by the level scene's LevelRoot when it wakes up.
    public void Begin(LevelRoot root)
    {
        if (--pendingLoads > 0) { SceneManager.UnloadSceneAsync(root.gameObject.scene); return; } // superseded by a newer StartLevel
        Root = root;
        levelScene = root.gameObject.scene;
        Physics2D.gravity = baseGravity * root.gravity;
        foreach (var r in root.rocketsInScene) { r.burnTime *= root.fuel; ApplySkin(r); }
        Queue = new List<Trash>(Root.trashInScene);
        RocketsLeft = Root.rocketsInScene.Count;
        RocketsUsed = Scored = Missed = Combo = MaxCombo = 0;
        Continued = Doubled = false;
        settleTimer = 0;

        if (CameraRig.I != null)
        {
            CameraRig.I.SetLevel(Root.Bounds, Root.Home);
            CameraRig.I.Intro();
        }
        Root.Launcher.Reload();
        Sfx.Music(true);
        if (titleOver) { State = GameState.Title; Portal.Banner(true); return; }
        if (UI.I != null) UI.I.Banner(Root.levelName);
        State = GameState.Playing;
        Portal.Message("gameplay_started");
    }

    public void Restart() => StartLevel(LevelIndex);

    // Between levels: an interstitial at most every few levels, never early in the session, never right after another ad.
    public void NextLevel()
    {
        int next = LevelIndex + 1;
        if (next >= LevelCount && PlayStory(LevelCount, GoToLevelSelect)) return;
        if (next >= LevelCount || !IsUnlocked(next)) { GoToLevelSelect(); return; }
        levelsSinceAd++;
        bool due = levelsSinceAd >= levelsPerInterstitial && Time.realtimeSinceStartup >= firstInterstitialAfter
                   && Time.realtimeSinceStartup - lastAdTime >= interstitialGap;
        if (!due) { StartLevel(next); return; }
        levelsSinceAd = 0;
        lastAdTime = Time.realtimeSinceStartup;
        Portal.Show(Portal.Interstitial, _ => StartLevel(next));
    }

    // The cutscene for this point in the story, if the player hasn't seen it yet.
    bool PlayStory(int beforeLevel, System.Action then)
    {
        if (SkipStory) return false;
        foreach (var c in cutscenes)
        {
            if (c == null || c.beforeLevel != beforeLevel || PlayerPrefs.GetInt("cs_" + beforeLevel, 0) == 1) continue;
            SetInt("cs_" + beforeLevel, 1);
            ClearLevel();
            menuBackdrop.SetActive(true);
            Portal.Banner(false);
            State = GameState.Cutscene;
            c.Play(then);
            return true;
        }
        return false;
    }

    // ---------- Rewarded ads (always the player's choice; a missing ad just hides the button) ----------

    public bool CanContinue => State == GameState.LevelLost && !Continued && rocketPrefab != null && Portal.CanAd(Portal.Rewarded);
    public bool CanSkip => State == GameState.LevelLost && Fails >= failsBeforeSkip && LevelIndex + 1 < LevelCount && Portal.CanAd(Portal.Rewarded);
    public bool CanDouble => State == GameState.LevelWon && !Doubled && LastCoins > 0 && Portal.CanAd(Portal.Rewarded);

    public void AdContinue() => Rewarded(() =>
    {
        Continued = true;
        var line = Root.rocketsInScene;
        var r = Instantiate(rocketPrefab, Root.transform);
        r.transform.position = new Vector3(-1.8f, 0.9f, 0f);
        r.burnTime *= Root.fuel;
        ApplySkin(r);
        line.Add(r);
        RocketsLeft++;
        State = GameState.Playing;
        Root.Launcher.Reload();
    });

    public void AdSkip() => Rewarded(() =>
    {
        SetInt("skip_" + LevelIndex, 1);
        lastAdTime = Time.realtimeSinceStartup; // the reward counts as this break's ad
        levelsSinceAd = 0;
        StartLevel(LevelIndex + 1);
    });

    public void AdDouble() => Rewarded(() =>
    {
        Doubled = true;
        SetInt("coins", Coins + LastCoins);
        LastCoins *= 2;
    });

    void Rewarded(System.Action reward) => Portal.Show(Portal.Rewarded, earned =>
    {
        lastAdTime = Time.realtimeSinceStartup;
        if (earned) reward();
    });

    // ---------- Shop ----------

    public int Skin => Mathf.Clamp(PlayerPrefs.GetInt("skin", 0), 0, rocketSkins.Length - 1);
    public bool Owns(int i) => i == 0 || PlayerPrefs.GetInt("own_" + i, 0) == 1;
    public bool CanAdCoins => Portal.CanAd(Portal.Rewarded);

    public void GoToShop()
    {
        ShowMenuScene();
        State = GameState.Shop;
        Portal.Banner(true);
    }

    // Equip an owned skin, or buy it if there are enough coins. False when the player can't afford it.
    public bool BuySkin(int i)
    {
        if (!Owns(i))
        {
            if (Coins < skinPrices[i]) return false;
            PlayerPrefs.SetInt("own_" + i, 1);
            SetInt("coins", Coins - skinPrices[i]);
        }
        SetInt("skin", i);
        return true;
    }

    public void AdCoins() => Rewarded(() => SetInt("coins", Coins + 50));

    void ApplySkin(Rocket r) { if (r.body != null && rocketSkins.Length > 0) r.body.sprite = rocketSkins[Skin]; }

    public void OnAdDone(string earned) => Portal.Finish(earned == "1"); // SendMessage from Portal.jslib
    public void OnPortalMute(string muted) => AudioListener.pause = muted == "1" || Portal.Showing; // platform audio/pause events, from the template

    public void TogglePause()
    {
        if (State == GameState.Playing)
        {
            State = GameState.Paused;
            Time.timeScale = 0f;
            Sfx.Thrust(false);
        }
        else if (State == GameState.Paused)
        {
            State = GameState.Playing;
            Time.timeScale = 1f;
            if (ActiveRocket != null && ActiveRocket.Fuel01 > 0) Sfx.Thrust(true);
        }
    }

    public int GetStars(int level) => PlayerPrefs.GetInt("stars_" + level, 0);
    public int Coins => PlayerPrefs.GetInt("coins", 0);
    public int PackCount => (LevelCount + packSize - 1) / packSize;
    public int PackNeed(int pack) => pack < packStars.Length ? packStars[pack] : packStars[packStars.Length - 1];
    public bool PackOpen(int pack) => TotalStars >= PackNeed(pack);

    public int TotalStars
    {
        get { int n = 0; for (int i = 0; i < LevelCount; i++) n += GetStars(i); return n; }
    }

    bool Cleared(int level) => GetStars(level) >= 1 || PlayerPrefs.GetInt("skip_" + level, 0) == 1;

    // Beat (or skip) the level before it, and have the stars for its pack.
    public bool IsUnlocked(int level) => (unlockAll && Debug.isDebugBuild) || ((level <= 0 || Cleared(level - 1)) && PackOpen(level / packSize));

    public List<Trash> TakeLoad(int max)
    {
        int n = Mathf.Min(max, Queue.Count);
        var load = Queue.GetRange(0, n);
        Queue.RemoveRange(0, n);
        load.Reverse(); // last = top = dropped first, so pieces drop in the level's order
        padCount = n;
        return load;
    }

    // ---------- Gameplay callbacks ----------

    public void OnRocketLaunched(Rocket r)
    {
        ActiveRocket = r;
        RocketsLeft--;
        RocketsUsed++;
        Combo = 0;
        if (CameraRig.I != null) CameraRig.I.Follow(r.Body);
    }

    public void OnRocketFinished(Rocket r)
    {
        if (ActiveRocket == r || ActiveRocket == null) ActiveRocket = null;
        Sfx.Thrust(false);
    }

    public void OnTrashFlying(Trash t)
    {
        if (t != null) live.Add(t);
        ActiveTrash = live.Count;
    }

    public void OnTrashScored(Trash t, TrashCan can)
    {
        if (!live.Remove(t)) return; // already counted, or left over from an old level
        ActiveTrash = live.Count;
        Scored++;
        Combo++;
        MaxCombo = Mathf.Max(MaxCombo, Combo);

        if (Combo >= 2)
        {
            if (UI.I != null) UI.I.Banner("COMBO x" + Combo, new Color(1.00f, 0.71f, 0.18f));
            Sfx.Play("combo", 1f, 1f + 0.12f * (Combo - 2));
            Juice.Shake(0.15f + 0.05f * Combo, 0.2f);
        }

        // Last piece in: a beat of freeze + big confetti so the win lands.
        if (TrashLeft == 0)
        {
            Juice.HitStop(0.12f);
            Juice.Shake(0.4f, 0.35f);
            Vector2 pos = can != null ? (Vector2)can.transform.position + Vector2.up * 2f : (Vector2)t.transform.position;
            Juice.Burst("confetti", pos, new Color(1.00f, 0.71f, 0.18f), 40);
            if (CameraRig.I != null) CameraRig.I.Punch(0.6f);
        }
    }

    public void OnTrashLittered(Trash t)
    {
        if (!live.Remove(t)) return;
        ActiveTrash = live.Count;
        Missed++;
        Combo = 0;
        Queue.Add(t); // it walks back to the pile after its miss animation
        TrashCan.BroadcastMiss(t.transform.position);
    }

    // ---------- End of level ----------

    void Win()
    {
        // Stars count rockets past the fewest that can carry the whole pile (5 per rocket).
        int extra = RocketsUsed - (Root.trashInScene.Count + 4) / 5;
        LastStars = extra <= 0 ? 3 : extra == 1 ? 2 : 1;
        if (LastStars > GetStars(LevelIndex)) SetInt("stars_" + LevelIndex, LastStars);
        LastCoins = LastStars * coinsPerStar + (MaxCombo >= 2 ? MaxCombo * coinsPerCombo : 0);
        SetInt("coins", Coins + LastCoins);
        Fails = 0;
        Portal.Message("gameplay_stopped");
        TrashCan.BroadcastWin();
        Sfx.Play("win");
        State = GameState.LevelWon;
    }

    void Lose()
    {
        Fails++;
        Portal.Message("gameplay_stopped");
        TrashCan.BroadcastLose();
        Sfx.Play("lose");
        Juice.Shake(0.3f, 0.3f);
        State = GameState.LevelLost;
    }

    // ---------- Save (PlayerPrefs ints, mirrored to Bridge storage as "key=value;...") ----------

    public void SetInt(string key, int value)
    {
        PlayerPrefs.SetInt(key, value);
        PlayerPrefs.Save();
        Portal.Save(SaveBlob());
    }

    string SaveBlob()
    {
        var sb = new System.Text.StringBuilder("coins=" + Coins);
        for (int i = 0; i < LevelCount; i++)
        {
            if (GetStars(i) > 0) sb.Append(";stars_" + i + "=" + GetStars(i));
            if (PlayerPrefs.GetInt("skip_" + i, 0) == 1) sb.Append(";skip_" + i + "=1");
        }
        for (int i = 0; i <= LevelCount; i++) if (PlayerPrefs.GetInt("cs_" + i, 0) == 1) sb.Append(";cs_" + i + "=1");
        sb.Append(";skin=" + Skin);
        for (int i = 1; i < rocketSkins.Length; i++) if (Owns(i)) sb.Append(";own_" + i + "=1");
        return sb.ToString();
    }

    // Takes the portal's save over the local one, but never loses stars either side has.
    static void LoadBlob(string blob)
    {
        if (string.IsNullOrEmpty(blob)) return;
        foreach (var pair in blob.Split(';'))
        {
            var kv = pair.Split('=');
            if (kv.Length != 2 || !int.TryParse(kv[1], out int v)) continue;
            PlayerPrefs.SetInt(kv[0], kv[0].StartsWith("stars_") ? Mathf.Max(v, PlayerPrefs.GetInt(kv[0], 0)) : v);
        }
        PlayerPrefs.Save();
    }

    // ---------- Helpers ----------

    // Everything lives in the level scene, so unloading it cleans the level.
    void ClearLevel()
    {
        Time.timeScale = 1f;
        Sfx.Thrust(false);
        if (levelScene.IsValid() && levelScene.isLoaded) SceneManager.UnloadSceneAsync(levelScene);
        Root = null;

        live.Clear();
        ActiveRocket = null;
        ActiveTrash = 0;
        padCount = 0;
        Queue.Clear();
    }

    void ShowMenuScene()
    {
        ClearLevel();
        menuBackdrop.SetActive(true);
        if (CameraRig.I != null)
        {
            CameraRig.I.SetLevel(MenuBounds, new Vector2(8, 6));
            CameraRig.I.FollowNone();
        }
    }
}
