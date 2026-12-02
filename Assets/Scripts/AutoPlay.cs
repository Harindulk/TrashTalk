#if UNITY_EDITOR
using System.Collections;
using System.Reflection;
using UnityEngine;

// Editor-only bot: proves each level is beatable by a player who uses the drop sight.
// Start from eval in Play mode: AutoPlay.RunAll(0, 29); read the "AUTOPLAY DONE" line in the console.
public class AutoPlay : MonoBehaviour
{
    const BindingFlags B = BindingFlags.NonPublic | BindingFlags.Instance;
    static readonly Vector2[] Shots =
    {
        V(55, 9), V(45, 10), V(65, 10), V(40, 12), V(70, 12), V(50, 13), V(35, 9), V(60, 14), V(75, 8), V(45, 7),
        V(70, 14), V(80, 12), V(60, 11), V(50, 11), V(65, 13), V(75, 13), V(40, 10), V(55, 12),
    };
    static Vector2 V(float deg, float speed) => new Vector2(Mathf.Cos(deg * Mathf.Deg2Rad), Mathf.Sin(deg * Mathf.Deg2Rad)) * speed;

    public static void RunAll(int from, int to)
    {
        Game.SkipStory = true;
        var go = new GameObject("AutoPlay");
        go.AddComponent<AutoPlay>().StartCoroutine(go.GetComponent<AutoPlay>().All(from, to));
    }

    IEnumerator All(int from, int to)
    {
        Time.timeScale = 2f;
        string summary = "";
        for (int lvl = from; lvl <= to; lvl++)
        {
            bool won = false;
            int tries = 0;
            // Retry the level with a different shot order until it's won (max 4 full attempts).
            for (int attempt = 0; attempt < 6 && !won; attempt++)
            {
                Game.I.StartLevel(lvl);
                yield return null;
                var tut = Game.I.Root != null ? Game.I.Root.GetComponent<Tutorial>() : null;
                if (tut != null) Destroy(tut); // its slow-mo fights the bot's time scale
                Time.timeScale = 2f;
                yield return new WaitForSeconds(2.5f);
                int shot = attempt * 3;
                while (Game.I.State == GameState.Playing)
                {
                    var la = Game.I.Root.Launcher;
                    if (!la.Ready) { yield return null; continue; }
                    var r = (Rocket)typeof(Launcher).GetField("rocket", B).GetValue(la);
                    la.HasRocket = false;
                    typeof(Launcher).GetField("rocket", B).SetValue(la, null);
                    r.Launch(Shots[shot++ % Shots.Length]);
                    tries++;
                    yield return Fly(r);
                    float t = 0;
                    while (Game.I.State == GameState.Playing && !Game.I.Root.Launcher.HasRocket && t < 12f) { t += Time.deltaTime; yield return null; }
                }
                won = Game.I.State == GameState.LevelWon;
                Debug.Log($"AUTOPLAY L{lvl + 1} attempt {attempt + 1}: {Game.I.State} scored={Game.I.Scored} missed={Game.I.Missed} stars={(won ? Game.I.LastStars : 0)}");
            }
            summary += $"L{lvl + 1}:{(won ? "WIN" : "FAIL")}({tries} rockets, {(won ? Game.I.LastStars : 0)}*) ";
        }
        Time.timeScale = 1f;
        Debug.Log("AUTOPLAY DONE " + summary);
        Destroy(gameObject);
    }

    // Drop when the predicted landing crosses the mouth of a can that accepts the next piece.
    IEnumerator Fly(Rocket r)
    {
        float lastErr = float.NaN;
        TrashCan lastCan = null;
        while (r != null && !r.Dead && r.Load.Count > 0)
        {
            TrashType next = r.Load[r.Load.Count - 1].Type;
            TrashCan best = null; float bestErr = 0;
            foreach (var c in TrashCan.All)
            {
                if (c == null || !c.Accepts(next)) continue;
                float err = LandX(r, c.MouthPos.y) - c.MouthPos.x;
                if (best == null || Mathf.Abs(err) < Mathf.Abs(bestErr)) { best = c; bestErr = err; }
            }
            if (best != null && best == lastCan && !float.IsNaN(lastErr) && Mathf.Sign(lastErr) != Mathf.Sign(bestErr) && Mathf.Abs(bestErr) < 1.5f)
            {
                r.Drop();
                lastErr = float.NaN; lastCan = null;
            }
            else { lastErr = bestErr; lastCan = best; }
            yield return null;
        }
        while (r != null && !r.Dead) yield return null;
    }

    static float LandX(Rocket r, float y)
    {
        Vector2 p = r.DropPos, v = r.DropVelocity;
        for (int i = 0; i < 400; i++)
        {
            v += Physics2D.gravity * 0.01f; p += v * 0.01f;
            if (v.y < 0 && p.y <= y) return p.x;
        }
        return p.x;
    }
}
#endif
