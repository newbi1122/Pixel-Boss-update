using System.Collections.Generic;
using UnityEngine;

/// Background tao bang code (khong can asset): troi hoang hon, sao, trang, nui nhieu lop (parallax),
/// rung thong, suong mu troi, tan lua bay va vignette.
/// Tu dong xuat hien khi scene co BossController (khong can keo tha). Boss noi gian -> troi do dan.
/// Neu scene da co background cu thi xoa/tat no di.
public class GameBackground : MonoBehaviour
{
    class Layer
    {
        public Transform t; public SpriteRenderer sr;
        public float f, tileW, baseY, yFollow, scrollMul;
        public bool scroll, tintRage;
    }

    [Header("Bo cuc")]
    [SerializeField] private float tileWidth = 48f;          // chieu rong 1 doan nen lap lai (don vi the gioi)
    [SerializeField] private int baseOrder = -100;           // sorting order thap nhat (phai nho hon nen dat/nhan vat)
    [SerializeField] private int seed = 7;                   // doi so nay de ra dia hinh khac
    [SerializeField, Range(0.3f, 1.5f)] private float heightScale = 1f;   // do cao nui/rung

    [Header("Mau troi")]
    [SerializeField] private Color skyTop = new Color(0.04f, 0.02f, 0.10f);
    [SerializeField] private Color skyMid = new Color(0.23f, 0.07f, 0.20f);
    [SerializeField] private Color skyBottom = new Color(0.70f, 0.25f, 0.18f);
    [SerializeField] private Color rageTint = new Color(1f, 0.55f, 0.5f);

    [Header("Hieu ung")]
    [SerializeField] private int emberCount = 45;
    [SerializeField] private float mistSpeed = 0.5f;
    [SerializeField] private bool vignette = true;
    [SerializeField, Range(0f, 1f)] private float vignetteStrength = 0.5f;

    Camera cam; BossController boss;
    float camY0, viewH0, viewW0, rageT;
    readonly List<Layer> layers = new List<Layer>();
    readonly List<Object> createdAssets = new List<Object>();
    SpriteRenderer skySR, starsSR, moonSR, vigSR;
    Transform[] ember = new Transform[0]; SpriteRenderer[] emberSR = new SpriteRenderer[0]; Vector2[] eVel = new Vector2[0]; float[] ePh = new float[0];
    float camX0;

    static bool sceneHooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { sceneHooked = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (!sceneHooked)
        {
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += OnSceneLoaded;
            sceneHooked = true;
        }
        EnsureExists();
    }

    static void OnSceneLoaded(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode m)
    {
        EnsureExists();
    }

    static void EnsureExists()
    {
        if (FindAnyObjectByType<GameBackground>() != null) return;
        if (FindAnyObjectByType<BossController>() == null) return;
        new GameObject("GameBackground").AddComponent<GameBackground>();
    }

    void Awake()
    {
        cam = Camera.main;
        if (cam == null || !cam.orthographic) { enabled = false; return; }
        tileWidth = Mathf.Max(1f, tileWidth);
        heightScale = Mathf.Max(0.1f, heightScale);
        emberCount = Mathf.Max(0, emberCount);
        boss = FindAnyObjectByType<BossController>();
        var cp = cam.transform.position;
        camX0 = cp.x; camY0 = cp.y;
        viewH0 = Mathf.Max(0.1f, cam.orthographicSize * 2f);
        viewW0 = Mathf.Max(0.1f, viewH0 * Mathf.Max(0.1f, cam.aspect));
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = skyTop;
        Build();
    }

    void OnDestroy()
    {
        for (int i = 0; i < createdAssets.Count; i++)
            if (createdAssets[i] != null) Destroy(createdAssets[i]);
        createdAssets.Clear();
    }

    // =============== Tao do hoa ===============
    void Build()
    {
        var rng = new System.Random(seed);

        // --- Troi (gradient doc) ---
        var skyTex = NewTex(1, 256, FilterMode.Bilinear, TextureWrapMode.Clamp);
        var sp = new Color32[256];
        for (int y = 0; y < 256; y++)
        {
            float k = y / 255f;                                   // 0 = chan troi, 1 = dinh troi
            sp[y] = k < 0.4f ? Color.Lerp(skyBottom, skyMid, k / 0.4f) : Color.Lerp(skyMid, skyTop, (k - 0.4f) / 0.6f);
        }
        skyTex.SetPixels32(sp); skyTex.Apply();
        skySR = NewSR("Sky", NewSprite(skyTex, new Rect(0, 0, 1, 256), new Vector2(.5f, .5f), 1f), baseOrder);

        // --- Sao ---
        var stTex = NewTex(512, 256, FilterMode.Point, TextureWrapMode.Repeat);
        var stPx = new Color32[512 * 256];
        for (int i = 0; i < 160; i++)
        {
            int x = rng.Next(1, 511);
            int y = Mathf.Clamp((int)(Mathf.Pow((float)rng.NextDouble(), 0.5f) * 255f), 20, 254);   // nhieu sao o phia tren
            float b = 0.5f + 0.5f * (float)rng.NextDouble();
            Color c = Color.Lerp(new Color(1f, 0.85f, 0.8f), new Color(0.8f, 0.9f, 1f), (float)rng.NextDouble()) * b;
            c.a = b;
            stPx[y * 512 + x] = c;
            if (rng.NextDouble() < 0.2) { stPx[y * 512 + x + 1] = c; stPx[(y + 1) * 512 + x] = c; }
        }
        stTex.SetPixels32(stPx); stTex.Apply();
        starsSR = AddTiled("Stars", stTex, baseOrder + 1, 0.985f, 1.15f, 0.98f, false).sr;

        // --- Trang ---
        var mTex = NewTex(128, 128, FilterMode.Bilinear, TextureWrapMode.Clamp);
        var mPx = new Color32[128 * 128];
        Color core = new Color(0.98f, 0.92f, 0.84f), glowC = new Color(1f, 0.55f, 0.45f);
        for (int y = 0; y < 128; y++)
            for (int x = 0; x < 128; x++)
            {
                float dx = (x - 63.5f) / 64f, dy = (y - 63.5f) / 64f, d = Mathf.Sqrt(dx * dx + dy * dy);
                float coreK = Mathf.Clamp01((0.32f - d) / 0.02f);
                float glow = Mathf.Pow(Mathf.Clamp01(1f - d), 2.4f) * 0.6f;
                Color c = Color.Lerp(glowC, core, coreK);
                if (coreK > 0f && Mathf.Sin(x * 0.45f) * Mathf.Sin(y * 0.55f + 1f) > 0.7f) c *= 0.88f;   // vet lom
                c.a = Mathf.Max(coreK, glow);
                mPx[y * 128 + x] = c;
            }
        mTex.SetPixels32(mPx); mTex.Apply();
        moonSR = NewSR("Moon", NewSprite(mTex, new Rect(0, 0, 128, 128), new Vector2(.5f, .5f), 128f), baseOrder + 2);
        moonSR.transform.localScale = Vector3.one * viewH0 * 0.28f;

        // --- Nui xa / nui giua / rung gan / suong ---
        AddTiled("MountainsFar", MakeMountains(rng, 3, 4, true, 60f, 55f, new Color(0.20f, 0.07f, 0.20f), new Color(0.58f, 0.22f, 0.26f)),
                 baseOrder + 3, 0.90f, 0.75f * heightScale, 0.90f, true);
        var mist = AddTiled("Mist", MakeMist(rng, 0.30f), baseOrder + 4, 0.70f, 0.30f, 0.85f, false);
        mist.scroll = true; mist.scrollMul = 1f;
        AddTiled("MountainsMid", MakeMountains(rng, 5, 4, true, 45f, 40f, new Color(0.12f, 0.04f, 0.15f), new Color(0.32f, 0.11f, 0.21f)),
                 baseOrder + 5, 0.75f, 0.55f * heightScale, 0.85f, true);
        AddTiled("Forest", MakeForest(rng, new Color(0.05f, 0.02f, 0.07f), new Color(0.13f, 0.045f, 0.11f)),
                 baseOrder + 6, 0.55f, 0.45f * heightScale, 0.80f, true);
        var mist2 = AddTiled("MistFront", MakeMist(rng, 0.20f), baseOrder + 7, 0.40f, 0.22f, 0.75f, false);
        mist2.scroll = true; mist2.scrollMul = 1.7f;

        // --- Tan lua ---
        var one = NewTex(1, 1, FilterMode.Point, TextureWrapMode.Clamp);
        one.SetPixel(0, 0, Color.white); one.Apply();
        var oneSpr = NewSprite(one, new Rect(0, 0, 1, 1), new Vector2(.5f, .5f), 1f);
        ember = new Transform[emberCount]; emberSR = new SpriteRenderer[emberCount];
        eVel = new Vector2[emberCount]; ePh = new float[emberCount];
        var cp = cam.transform.position;
        for (int i = 0; i < emberCount; i++)
        {
            var sr = NewSR("Ember", oneSpr, baseOrder + 8);
            float sz = Random.Range(0.05f, 0.13f);
            sr.transform.localScale = new Vector3(sz, sz, 1f);
            sr.transform.position = new Vector3(cp.x + Random.Range(-viewW0 * 0.6f, viewW0 * 0.6f),
                                                cp.y + Random.Range(-viewH0 * 0.5f, viewH0 * 0.5f), cp.z + 10f);
            ember[i] = sr.transform; emberSR[i] = sr;
            eVel[i] = new Vector2(Random.Range(-0.3f, 0.3f), Random.Range(0.6f, 2.0f));
            ePh[i] = Random.Range(0f, 6.28f);
        }

        // --- Vignette ---
        if (vignette)
        {
            var vt = NewTex(128, 128, FilterMode.Bilinear, TextureWrapMode.Clamp);
            var vp = new Color32[128 * 128];
            for (int y = 0; y < 128; y++)
                for (int x = 0; x < 128; x++)
                {
                    float dx = (x - 63.5f) / 64f, dy = (y - 63.5f) / 64f, d = Mathf.Sqrt(dx * dx + dy * dy);
                    float t = Mathf.Clamp01((d - 0.55f) / 0.7f); t = t * t * (3f - 2f * t);
                    vp[y * 128 + x] = new Color(0f, 0f, 0f, t * vignetteStrength);
                }
            vt.SetPixels32(vp); vt.Apply();
            vigSR = NewSR("Vignette", NewSprite(vt, new Rect(0, 0, 128, 128), new Vector2(.5f, .5f), 128f), 90);
        }
    }

    Texture2D NewTex(int w, int h, FilterMode fm, TextureWrapMode wm)
    {
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = fm, wrapMode = wm };
        createdAssets.Add(t);
        return t;
    }

    Sprite NewSprite(Texture2D tex, Rect rect, Vector2 pivot, float ppu, uint extrude = 0, SpriteMeshType meshType = SpriteMeshType.Tight)
    {
        var s = Sprite.Create(tex, rect, pivot, ppu, extrude, meshType);
        createdAssets.Add(s);
        return s;
    }

    SpriteRenderer NewSR(string name, Sprite spr, int order)
    {
        var go = new GameObject(name);
        go.transform.SetParent(transform, false);
        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = spr; sr.sortingOrder = order;
        return sr;
    }

    // Lop nen lap lai theo chieu ngang (texture phai tuan hoan)
    Layer AddTiled(string name, Texture2D tex, int order, float f, float heightFrac, float yFollow, bool tint)
    {
        var spr = NewSprite(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(.5f, .5f),
                            tex.width / tileWidth, 0, SpriteMeshType.FullRect);
        var sr = NewSR(name, spr, order);
        sr.drawMode = SpriteDrawMode.Tiled;
        float nh = tex.height / (tex.width / tileWidth);
        sr.size = new Vector2(tileWidth * 5f, nh);
        float H = viewH0 * heightFrac;
        sr.transform.localScale = new Vector3(1f, H / nh, 1f);
        var L = new Layer
        {
            t = sr.transform, sr = sr, f = f, tileW = tileWidth, yFollow = yFollow, tintRage = tint,
            baseY = camY0 - viewH0 * 0.5f + H * 0.5f
        };
        layers.Add(L);
        return L;
    }

    // Nui: tong cac song sin tan so nguyen -> lap lai lien mach
    Texture2D MakeMountains(System.Random rng, int baseFreq, int octaves, bool ridged, float baseH, float scale, Color body, Color rim)
    {
        const int W = 512, H = 256;
        var tex = NewTex(W, H, FilterMode.Bilinear, TextureWrapMode.Clamp);
        var px = new Color32[W * H];
        var phase = new float[octaves];
        for (int k = 0; k < octaves; k++) phase[k] = (float)rng.NextDouble();
        for (int x = 0; x < W; x++)
        {
            float u = x / (float)W, sum = 0f, a = 1f;
            for (int k = 0; k < octaves; k++)
            {
                float s = Mathf.Sin((u * (baseFreq << k) + phase[k]) * Mathf.PI * 2f);
                sum += a * (ridged ? 1f - Mathf.Abs(s) : s);
                a *= 0.5f;
            }
            int h = Mathf.Clamp(Mathf.RoundToInt(baseH + sum * scale), 4, H - 2);
            for (int y = 0; y < h; y++)
                px[y * W + x] = Color.Lerp(rim, body, Mathf.Clamp01((h - y) / 26f));   // vien sang o dinh nui
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    // Rung thong: doi tho + cay hinh tam giac, lap lai lien mach
    Texture2D MakeForest(System.Random rng, Color body, Color rim)
    {
        const int W = 512, H = 256;
        var tex = NewTex(W, H, FilterMode.Bilinear, TextureWrapMode.Clamp);
        var px = new Color32[W * H];
        var hgt = new float[W];
        float p1 = (float)rng.NextDouble(), p2 = (float)rng.NextDouble();
        for (int x = 0; x < W; x++)
        {
            float u = x / (float)W;
            hgt[x] = 22f + 10f * Mathf.Sin((u * 2f + p1) * Mathf.PI * 2f) + 6f * Mathf.Sin((u * 5f + p2) * Mathf.PI * 2f);
        }
        var baseH = (float[])hgt.Clone();
        for (int t = 0; t < 46; t++)
        {
            int xc = rng.Next(W), w = 12 + rng.Next(16), th = 30 + rng.Next(55);
            for (int dx = -w / 2; dx <= w / 2; dx++)
            {
                int col = (xc + dx + W) % W;
                float prof = th * (1f - Mathf.Abs(dx) / (w / 2f));
                float tier = Mathf.Floor(prof / 9f) * 9f;                 // tang canh cho giong cay thong
                prof = Mathf.Lerp(prof, tier + 5f, 0.5f);
                hgt[col] = Mathf.Max(hgt[col], baseH[col] + prof);
            }
        }
        for (int x = 0; x < W; x++)
        {
            int h = Mathf.Clamp(Mathf.RoundToInt(hgt[x]), 2, H - 2);
            for (int y = 0; y < h; y++)
                px[y * W + x] = Color.Lerp(rim, body, Mathf.Clamp01((h - y) / 14f));
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    // Suong mu: dam may mem, alpha thap
    Texture2D MakeMist(System.Random rng, float maxAlpha)
    {
        const int W = 512, H = 64;
        var tex = NewTex(W, H, FilterMode.Bilinear, TextureWrapMode.Clamp);
        var px = new Color32[W * H];
        float p1 = (float)rng.NextDouble(), p2 = (float)rng.NextDouble(), p3 = (float)rng.NextDouble();
        for (int x = 0; x < W; x++)
        {
            float u = x / (float)W;
            float n = (Mathf.Sin((u * 2f + p1) * Mathf.PI * 2f) + 0.6f * Mathf.Sin((u * 5f + p2) * Mathf.PI * 2f)
                       + 0.3f * Mathf.Sin((u * 9f + p3) * Mathf.PI * 2f)) / 1.9f * 0.5f + 0.5f;
            for (int y = 0; y < H; y++)
            {
                float vert = Mathf.Sin(Mathf.PI * y / (H - 1f));
                px[y * W + x] = new Color(0.85f, 0.45f, 0.45f, n * n * vert * maxAlpha);
            }
        }
        tex.SetPixels32(px); tex.Apply();
        return tex;
    }

    // =============== Cap nhat moi frame ===============
    void LateUpdate()
    {
        if (cam == null) cam = Camera.main;
        if (cam == null) return;
        if (boss == null) boss = FindAnyObjectByType<BossController>();
        Vector3 cp = cam.transform.position;
        float viewH = Mathf.Max(0.1f, cam.orthographicSize * 2f);
        float viewW = Mathf.Max(0.1f, viewH * Mathf.Max(0.1f, cam.aspect));
        float dt = Time.deltaTime, z = cp.z + 10f;

        bool rage = boss != null && boss.IsEnraged;
        rageT = Mathf.MoveTowards(rageT, rage ? 1f : 0f, dt * 0.4f);

        // troi + vignette bam theo camera
        if (skySR != null)
        {
            skySR.transform.position = new Vector3(cp.x, cp.y, z);
            skySR.transform.localScale = new Vector3(viewW * 1.1f, viewH * 1.1f / 256f, 1f);
            skySR.color = Color.Lerp(Color.white, rageTint, rageT);
        }
        if (vigSR != null)
        {
            vigSR.transform.position = new Vector3(cp.x, cp.y, z);
            vigSR.transform.localScale = new Vector3(viewW * 1.05f, viewH * 1.05f, 1f);
        }

        // trang (parallax rat cham)
        if (moonSR != null)
        {
            moonSR.transform.position = new Vector3(camX0 + (cp.x - camX0) * 0.96f + viewW0 * 0.22f,
                                                    camY0 + (cp.y - camY0) * 0.95f + viewH0 * 0.27f, z);
            moonSR.color = Color.Lerp(Color.white, new Color(1f, 0.6f, 0.55f), rageT);
        }

        // sao nhap nhay
        if (starsSR != null)
            starsSR.color = new Color(1f, 1f, 1f, 0.8f + 0.2f * Mathf.Sin(Time.time * 1.7f));

        // cac lop parallax
        for (int i = 0; i < layers.Count; i++)
        {
            var L = layers[i];
            if (L.t == null || L.sr == null) continue;
            float s = cp.x * (1f - L.f) + (L.scroll ? Time.time * mistSpeed * L.scrollMul : 0f);
            float x = cp.x - Mathf.Repeat(s, L.tileW);
            float y = L.baseY + (cp.y - camY0) * L.yFollow;
            L.t.position = new Vector3(x, y, z);
            if (L.tintRage) L.sr.color = Color.Lerp(Color.white, new Color(1f, 0.72f, 0.72f), rageT);
        }

        // tan lua bay len
        float spd = 1f + 0.7f * rageT;
        float spanW = viewW * 1.2f + 2f;
        float minX = cp.x - spanW * 0.5f;
        for (int i = 0; i < ember.Length; i++)
        {
            if (ember[i] == null || emberSR[i] == null) continue;
            var p = ember[i].position;
            p.x += (eVel[i].x + Mathf.Sin(Time.time * 1.3f + ePh[i]) * 0.5f) * dt * spd;
            p.y += eVel[i].y * dt * spd;
            if (p.y > cp.y + viewH * 0.5f + 0.5f)
            {
                p.y = cp.y - viewH * 0.5f - 0.5f;
                p.x = cp.x + Random.Range(-viewW * 0.6f, viewW * 0.6f);
            }
            p.x = minX + Mathf.Repeat(p.x - minX, spanW);
            p.z = z;
            ember[i].position = p;
            float fl = 0.5f + 0.5f * Mathf.Sin(Time.time * (3f + ePh[i]) + ePh[i] * 5f);
            emberSR[i].color = new Color(1f, 0.45f + 0.35f * fl, 0.15f, 0.35f + 0.55f * fl);
        }
    }
}
