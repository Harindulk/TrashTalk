using System;
using System.Runtime.InteropServices;
using UnityEngine;

// Playgama Bridge (Portal.jslib + the TrashTalk-Playgama WebGL template). Outside that build there is no SDK:
// ads report "not available" so their buttons hide and nothing blocks play. In the Editor ads "play" instantly for testing.
public static class Portal
{
    public const int Interstitial = 0, Rewarded = 1;

#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern int TT_Has();
    [DllImport("__Internal")] static extern int TT_CanAd(int kind);
    [DllImport("__Internal")] static extern void TT_ShowAd(int kind);
    [DllImport("__Internal")] static extern void TT_Message(string msg);
    [DllImport("__Internal")] static extern void TT_Save(string data);
    [DllImport("__Internal")] static extern string TT_Load();
    [DllImport("__Internal")] static extern void TT_Banner(int show);
    public static bool Has => TT_Has() == 1;
    public static bool CanAd(int kind) => Has && TT_CanAd(kind) == 1;
#else
    static void TT_ShowAd(int kind) => Game.I.OnAdDone("1");
    static void TT_Message(string msg) { }
    static void TT_Save(string data) { }
    static string TT_Load() => "";
    static void TT_Banner(int show) { }
    public static bool Has => false;
    public static bool CanAd(int kind) => Application.isEditor;
#endif

    public static bool Showing { get; private set; }
    static Action<bool> pending;
    static float savedScale = 1f;

    // done(true) only when a rewarded ad paid out; interstitials always finish with true. Game is paused and muted meanwhile.
    public static void Show(int kind, Action<bool> done)
    {
        if (Showing || !CanAd(kind)) { done(kind == Interstitial); return; }
        Showing = true;
        pending = done;
        savedScale = Time.timeScale;
        Time.timeScale = 0f;
        AudioListener.pause = true;
        TT_ShowAd(kind);
    }

    // Called from the page (SendMessage to Systems -> Game.OnAdDone).
    public static void Finish(bool earned)
    {
        if (!Showing) return;
        Showing = false;
        Time.timeScale = savedScale;
        AudioListener.pause = false;
        var d = pending;
        pending = null;
        d?.Invoke(earned);
    }

    public static void Message(string msg) => TT_Message(msg); // game_ready, gameplay_started, gameplay_stopped
    public static void Banner(bool show) => TT_Banner(show ? 1 : 0);
    public static void Save(string data) => TT_Save(data);
    public static string Load() => TT_Load();
}
