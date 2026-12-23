using System.Collections;
using UnityEngine;

/// Hieu ung tao bang code (khong can asset): bui, tia lua, vong song, dau "!", rung man hinh, hit-stop.
public static class Fx
{
    static Sprite square, ring, excl;
    static FxRunner runner;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic()
    {
        square = null; ring = null; excl = null; runner = null;
        Time.timeScale = 1f;
    }

    static Sprite Square()
    {
        if (square == null || square.texture == null)
        {
            var t = new Texture2D(1, 1) { filterMode = FilterMode.Point };
            t.SetPixel(0, 0, Color.white); t.Apply();
            square = Sprite.Create(t, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
        }
        return square;
    }
    static Sprite Ring()
    {
        if (ring == null || ring.texture == null)
        {
            int n = 64; var t = new Texture2D(n, n) { filterMode = FilterMode.Point };
            for (int x = 0; x < n; x++) for (int y = 0; y < n; y++)
            {
                float d = Vector2.Distance(new Vector2(x + .5f, y + .5f), new Vector2(n / 2f, n / 2f));
                t.SetPixel(x, y, (d <= n / 2f && d >= n / 2f - 3f) ? Color.white : Color.clear);
            }
            t.Apply();
            ring = Sprite.Create(t, new Rect(0, 0, n, n), new Vector2(.5f, .5f), n);
        }
        return ring;
    }
    static Sprite Excl()
    {
        if (excl == null || excl.texture == null)
        {
            var t = new Texture2D(4, 10) { filterMode = FilterMode.Point };
            for (int x = 0; x < 4; x++) for (int y = 0; y < 10; y++)
                t.SetPixel(x, y, ((x == 1 || x == 2) && (y >= 4 || y <= 1)) ? new Color(1f, .9f, .2f) : Color.clear);
            t.Apply();
            excl = Sprite.Create(t, new Rect(0, 0, 4, 10), new Vector2(.5f, 0f), 12f);
        }
        return excl;
    }
    static FxRunner Runner()
    {
        if (runner == null) runner = new GameObject("FxRunner").AddComponent<FxRunner>();
        return runner;
    }
    internal static void ClearRunner(FxRunner r) { if (runner == r) runner = null; }

    public static void Burst(Vector3 pos, Color c, int count, float speed, float life,
                             float size = 0.12f, float gravity = 6f, Vector2 bias = default)
    {
        for (int i = 0; i < count; i++)
        {
            var go = new GameObject("Fx");
            go.transform.position = pos;
            go.transform.localScale = Vector3.one * size * Random.Range(.6f, 1.2f);
            var sr = go.AddComponent<SpriteRenderer>();
            sr.sprite = Square(); sr.color = c; sr.sortingOrder = 50;
            var p = go.AddComponent<FxParticle>();
            float a = Random.Range(0f, Mathf.PI * 2f);
            p.vel = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * speed * Random.Range(.4f, 1f) + bias;
            p.gravity = gravity; p.life = life * Random.Range(.7f, 1.2f);
        }
    }

    public static void Dust(Vector3 pos, int dir = 1)
    {
        Burst(pos + Vector3.up * .1f, new Color(.75f, .72f, .65f, .9f), 8, 1.5f, .45f, .16f, 0f, new Vector2(dir * 2f, .8f));
    }

    public static void Ring(Vector3 pos, Color c, float radius, float life)
    {
        var go = new GameObject("FxRing");
        go.transform.position = pos;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Ring(); sr.color = c; sr.sortingOrder = 49;
        var r = go.AddComponent<FxRing>(); r.radius = radius; r.life = life; r.color = c;
    }

    public static void Spark(Vector3 pos)
    {
        Burst(pos, new Color(1f, .9f, .4f), 14, 6f, .35f, .1f, 0f);
        Burst(pos, Color.white, 6, 4f, .25f, .08f, 0f);
        Ring(pos, Color.white, 1.2f, .25f);
    }

    public static void Warn(Transform t, float height, float time)
    {
        if (t == null) return;
        var go = new GameObject("FxWarn");
        go.transform.position = t.position + Vector3.up * height;
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = Excl(); sr.sortingOrder = 60;
        go.AddComponent<FxWarn>().Init(t, height, time);
    }

    public static void Shake(float mag, float dur)
    {
        if (dur <= 0f || mag <= 0f) return;
        Runner().AddShake(mag, dur);
    }
    public static void HitStop(float sec)
    {
        if (sec <= 0f) return;
        Runner().TriggerHitStop(sec);
    }
}

public class FxParticle : MonoBehaviour
{
    public Vector2 vel; public float gravity, life; float t; SpriteRenderer sr; Color c0; Vector3 s0;
    void Awake() { sr = GetComponent<SpriteRenderer>(); }
    void Start() { if (sr != null) c0 = sr.color; s0 = transform.localScale; }
    void Update()
    {
        t += Time.deltaTime;
        if (t >= life || life <= 0f || sr == null) { Destroy(gameObject); return; }
        transform.position += (Vector3)(vel * Time.deltaTime);
        vel.y -= gravity * Time.deltaTime;
        float k = 1f - t / life;
        sr.color = new Color(c0.r, c0.g, c0.b, c0.a * k);
        transform.localScale = s0 * (0.4f + 0.6f * k);
    }
}

public class FxRing : MonoBehaviour
{
    public float radius, life; public Color color; float t; SpriteRenderer sr;
    void Awake() { sr = GetComponent<SpriteRenderer>(); }
    void Update()
    {
        t += Time.deltaTime;
        if (t >= life || life <= 0f || sr == null) { Destroy(gameObject); return; }
        float k = t / life;
        transform.localScale = Vector3.one * Mathf.Lerp(.2f, radius * 2f, 1f - (1f - k) * (1f - k));
        sr.color = new Color(color.r, color.g, color.b, color.a * (1f - k));
    }
}

public class FxWarn : MonoBehaviour
{
    Transform follow; float height, time, t;
    public void Init(Transform f, float h, float tm) { follow = f; height = h; time = tm; }
    void Update()
    {
        t += Time.deltaTime;
        if (t >= time || follow == null) { Destroy(gameObject); return; }
        float pop = Mathf.Min(1f, t / 0.1f) * (1f + 0.15f * Mathf.Sin(t * 30f));
        transform.localScale = Vector3.one * pop;
        transform.position = follow.position + Vector3.up * (height + 0.1f * Mathf.Sin(t * 12f));
    }
}

public class FxRunner : MonoBehaviour
{
    float shakeMag, shakeT, hitStopUntil;
    Vector3 lastOff;
    Camera lastCam;
    Coroutine hitStopCo;

    public void AddShake(float mag, float dur)
    {
        shakeMag = Mathf.Max(shakeMag, mag);
        shakeT = Mathf.Max(shakeT, dur);
    }

    public void TriggerHitStop(float sec)
    {
        hitStopUntil = Mathf.Max(hitStopUntil, Time.unscaledTime + sec);
        if (hitStopCo == null) hitStopCo = StartCoroutine(HitStopCo());
    }

    IEnumerator HitStopCo()
    {
        Time.timeScale = 0.05f;
        while (Time.unscaledTime < hitStopUntil) yield return null;
        Time.timeScale = 1f;
        hitStopCo = null;
    }

    void ClearCameraOffset()
    {
        if (lastCam != null) lastCam.transform.position -= lastOff;
        lastOff = Vector3.zero;
        lastCam = null;
    }

    void LateUpdate()
    {
        var cam = Camera.main;
        if (lastCam != null && lastCam != cam) ClearCameraOffset();
        if (cam == null) return;

        if (lastCam == cam) cam.transform.position -= lastOff;

        Vector3 off = Vector3.zero;
        if (shakeT > 0f)
        {
            shakeT -= Time.unscaledDeltaTime;
            off = (Vector3)(Random.insideUnitCircle * shakeMag);
            if (shakeT <= 0f) { shakeMag = 0f; shakeT = 0f; off = Vector3.zero; }
        }
        cam.transform.position += off;
        lastOff = off;
        lastCam = off == Vector3.zero ? null : cam;
    }

    void OnDisable()
    {
        ClearCameraOffset();
        if (hitStopCo != null) { StopCoroutine(hitStopCo); hitStopCo = null; }
        hitStopUntil = 0f;
        Time.timeScale = 1f;
    }

    void OnDestroy()
    {
        ClearCameraOffset();
        Time.timeScale = 1f;
        Fx.ClearRunner(this);
    }
}
