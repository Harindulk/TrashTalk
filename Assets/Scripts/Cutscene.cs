using System;
using UnityEngine;

// A comic-strip cutscene on the UI canvas: its panels pop in one per tap (the full-screen button calls Next), SKIP ends it.
// Game plays it once per save, before level `beforeLevel` (LevelCount = after the last level).
public class Cutscene : MonoBehaviour
{
    public int beforeLevel;
    public GameObject[] panels;   // each with UIPop, shown in order

    Action done;
    int shown;

    public void Play(Action onDone)
    {
        done = onDone;
        shown = 0;
        foreach (var p in panels) p.SetActive(false);
        gameObject.SetActive(true);
        Next();
    }

    public void Next()
    {
        if (shown >= panels.Length) { Finish(); return; }
        panels[shown++].SetActive(true);
        Sfx.Play("pop", 0.8f, 0.9f + 0.1f * shown);
    }

    public void Skip() => Finish();

    void Finish()
    {
        if (!gameObject.activeSelf) return;
        gameObject.SetActive(false);
        var d = done;
        done = null;
        d?.Invoke();
    }
}
