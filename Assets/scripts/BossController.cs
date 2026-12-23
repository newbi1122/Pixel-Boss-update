using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

/// Boss AI hoc diem v2.
/// - Tinh huong (context) = hanh dong nguoi choi x khoang cach (Gan/Giua/Xa) x co mui ten x boss noi gian.
/// - Diem hoc theo trung binh truot (EMA) nen boss QUEN dan cach cu va thich nghi nhanh khi nguoi choi doi chieu.
/// - UCB: hanh dong it thu se duoc uu tien thu -> kham pha thong minh hon random.
/// - Du doan hanh dong tiep theo cua nguoi choi bang ma tran chuyen trang thai (Markov).
/// - Chong lap lai: lap 1 hanh dong nhieu lan se bi tru diem -> kho doc.
/// - Reset: phim F9 (bam 2 lan), nut tren man hinh, ContextMenu, hoac tick resetOnPlay.
[RequireComponent(typeof(Rigidbody2D), typeof(SpriteRenderer))]
public class BossController : MonoBehaviour
{
    enum State { Chase, Attack, Dodge, Counter, Hurt, Dead }
    enum BAct { Attack, Dodge, Counter, Approach, Charge, Wave }
    static readonly string[] ActNames = { "Attack", "Dodge", "Counter", "Approach", "Charge", "Wave" };
    static readonly string[] PlNames = { "Idle", "Run", "Jump", "Dash", "Shoot", "Counter" };
    const int NPl = 6, NBand = 3, NAct = 6;
    const int NCtx = NPl * NBand * 2 * 2;                  // 72
    const string KScore = "BossAI2_", KVisit = "BossN2_";
    const int NResp = 6;
    const string KEval = "BossEval_", KResp = "BossResp_", KRespA = "BossRespA_";
    enum PResp { Stay, Retreat, Jump, Shoot, Dash, Counter }     // phan ung cua nguoi choi truoc hanh dong cua boss

    [Header("Man choi (boss giu ho so hoc loi danh qua cac man)")]
    [SerializeField] private int forceLevel = 0;              // 0 = dung man da luu

    [Header("Reset")]
    [SerializeField] private bool resetOnPlay = false;        // tick = xoa sach du lieu hoc moi lan bam Play
    [SerializeField] private Key resetKey = Key.F9;           // bam 2 lan trong 3 giay de xac nhan
    [SerializeField] private bool showDebug = false;          // hien thong tin AI tren man hinh

    [Header("Chi so (man 1)")]
    [SerializeField] private int maxHealth = 300;
    [SerializeField] private float moveSpeed = 3.5f;

    [Header("Danh combo")]
    [SerializeField] private float attackRange = 2.2f;
    [SerializeField] private int attackDamage = 10;
    [SerializeField] private Vector2 hitOffset = new Vector2(1.5f, 1.0f);
    [SerializeField] private float hitRadius = 1.3f;
    [SerializeField] private float lungeSpeed = 6f;

    [Header("Dash ne")]
    [SerializeField] private float dodgeSpeed = 11f;

    [Header("Phan don")]
    [SerializeField] private float counterHold = 0.7f;
    [SerializeField] private int counterDamage = 20;
    [SerializeField] private float counterLunge = 12f;
    [SerializeField] private float parryStun = 1f;

    [Header("Hoi chieu (giay)")]
    [SerializeField] private float attackCooldown = 1.5f;
    [SerializeField] private float dodgeCooldown = 3f;
    [SerializeField] private float counterCooldown = 4f;
    [SerializeField] private float chargeCooldown = 4f;
    [SerializeField] private float waveCooldown = 5f;

    [Header("Ky nang pha the dung xa")]
    [SerializeField] private float chargeSpeed = 15f;
    [SerializeField] private float waveSpeed = 12f;
    [SerializeField] private int waveDamage = 8;

    [Header("Nhan biet mui ten")]
    [SerializeField] private float reactDistance = 7f;
    [SerializeField] private float reactCooldown = 1.2f;

    [Header("AI hoc diem")]
    [SerializeField] private float decisionInterval = 0.3f;
    [SerializeField] private float exploreRate = 0.05f;       // ti le thu ngau nhien (da co UCB nen de thap)
    [SerializeField] private float ucbWeight = 0.5f;          // muc uu tien thu hanh dong it duoc thu
    [SerializeField] private float learnRate = 0.2f;          // toc do cap nhat diem (EMA). Cao = thich nghi nhanh, quen nhanh
    [SerializeField] private float repeatPenalty = 0.35f;     // tru diem moi lan lap lai cung 1 hanh dong lien tiep
    [SerializeField] private float evalWeight = 1f;           // muc tin vao danh gia "hanh dong boss vs phan ung nguoi choi"
    [SerializeField] private float evalRate = 0.15f;          // toc do cap nhat bang danh gia
    [SerializeField] private float shapeWeight = 0.5f;        // thuong/phat them theo phan ung (bi counter, bi dash ne...)
    [SerializeField] private bool keepPressure = true;        // luon ep sat nguoi choi thay vi dung yen
    [SerializeField] private float failPenalty = 0.1f;
    [SerializeField] private float damagePenalty = 0.5f;
    [SerializeField] private float approachTime = 1.6f;
    [SerializeField] private bool saveScores = true;

    [Header("Hoc loi danh nguoi choi")]
    [SerializeField] private float styleWeight = 1f;
    [SerializeField] private float profileRate = 0.1f;
    [SerializeField] private float reactionAlpha = 0.25f;
    [SerializeField] private float maxFeint = 0.45f;
    [SerializeField] private float predictWeight = 1f;        // muc tin vao du doan hanh dong ke tiep (0 = tat)
    [SerializeField] private float transDecay = 0.97f;        // quen dan thoi quen cu cua nguoi choi

    [Header("Animation (Boss_xxx_Right, frame 96x96)")]
    [SerializeField] private Sprite[] idleFrames;
    [SerializeField] private Sprite[] walkFrames;
    [SerializeField] private Sprite[] dodgeFrames;
    [SerializeField] private Sprite[] comboFrames;
    [SerializeField] private Sprite[] counterFrames;
    [SerializeField] private Sprite[] hurtFrames;
    [SerializeField] private float fps = 10f;
    [SerializeField] private float actionFps = 14f;

    public int Health { get; private set; }
    public bool IsDead { get { return state == State.Dead; } }

    State state = State.Chase;
    Rigidbody2D rb; SpriteRenderer sr;
    playercontroller pc; Transform player;
    int facing = 1; Vector3 baseScale;
    float atkCd = 1f, dodgeCd, counterCd, reactCd;
    bool invulnerable, counterOpen, parried, stunned;
    float lastHitDir = 1f;
    Sprite[] anim; float animT, animFps; bool animLoop;
    Coroutine flashCo;
    GUIStyle bigStyle, smStyle;

    // --- AI ---
    readonly float[,] score = new float[NCtx, NAct];
    readonly int[,] visits = new int[NCtx, NAct];
    bool pending, tookDamage, dodgeAvoided, attackLanded;
    int pCtx; BAct pAct;
    float decisionTimer = 0.6f, approachTimer, approachStart, chargeCd, waveCd;
    bool waveHit, cleared;
    int lastAct = -1, streak;

    // --- Danh gia hanh dong boss theo phan ung nguoi choi ---
    readonly float[,] evalV = new float[NAct, NResp];                     // gia tri hanh dong khi nguoi choi phan ung kieu r
    readonly float[,,,] respN = new float[NPl, NBand, NAct, NResp];       // dem: (hanh dong nguoi choi, khoang cach, hanh dong boss) -> phan ung
    readonly float[,] respA = new float[NAct, NResp];                     // dem tong quat theo hanh dong boss
    int respSeen = -1, rPa, rBand;
    float respPX0, respSide = 1f;
    string lastEval = "-";

    // --- Man choi ---
    int level, curMaxHealth, curAttackDamage, curCounterDamage, curWaveDamage;
    float curMoveSpeed, cdLevelMul = 1f;
    bool Enraged { get { return Health < curMaxHealth * 0.5f; } }
    public bool IsEnraged { get { return state != State.Dead && Enraged; } }   // GameBackground dung de doi mau troi
    float CdMul { get { return cdLevelMul * (Enraged ? 0.8f : 1f); } }
    string lastDecision = "-";

    // --- Ho so loi danh nguoi choi ---
    readonly float[] share = new float[6];
    readonly float[,] trans = new float[NPl, NPl];           // trans[a,b]: tu hanh dong a nguoi choi chuyen sang b
    int lastPA = 0;
    float farShare, rCounter, rDash, rJump, observed, watchTimer, saveTimer = 3f;
    bool watching, sawCounter, sawDash, sawJump;

    // --- Reset ---
    bool skipSave; float resetConfirmUntil;

#if UNITY_EDITOR
    [ContextMenu("Auto Fill Sprites (Boss)")]
    void AutoFill()
    {
        idleFrames = Load("Idle"); walkFrames = Load("Walk"); dodgeFrames = Load("DodgeDash");
        comboFrames = Load("ComboAttack"); counterFrames = Load("Counter"); hurtFrames = Load("Hurt");
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"Boss: Idle {idleFrames.Length}, Walk {walkFrames.Length}, Dodge {dodgeFrames.Length}, " +
                  $"Combo {comboFrames.Length}, Counter {counterFrames.Length}, Hurt {hurtFrames.Length}");
    }
    Sprite[] Load(string action)
    {
        var g = UnityEditor.AssetDatabase.FindAssets("Boss_" + action + "_Right t:Texture2D");
        if (g.Length == 0) { Debug.LogWarning("Khong thay Boss_" + action + "_Right"); return new Sprite[0]; }
        var p = UnityEditor.AssetDatabase.GUIDToAssetPath(g[0]);
        var arr = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()
                  .OrderBy(s => s.name.Length).ThenBy(s => s.name).ToArray();
        if (arr.Length == 0) Debug.LogWarning(action + ": chua cat sprite (Multiple, Grid 96x96)");
        return arr;
    }
#endif

    // =============== RESET ===============
    [ContextMenu("Reset AI Scores")]
    public void ResetAll()
    {
        ClearData();
        Debug.Log("Da reset diem AI, ho so nguoi choi va man choi");
        if (Application.isPlaying)
        {
            skipSave = true;                                  // tranh OnDestroy ghi de lai du lieu cu
            StopAllCoroutines();
            Time.timeScale = 1f;
            UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
        }
    }

    void ClearData()
    {
        for (int c = 0; c < NCtx; c++)
            for (int a = 0; a < NAct; a++)
            {
                score[c, a] = 0f; visits[c, a] = 0;
                PlayerPrefs.DeleteKey(KScore + c + "_" + a);
                PlayerPrefs.DeleteKey(KVisit + c + "_" + a);
            }
        for (int c = 0; c < 24; c++) for (int a = 0; a < 6; a++) PlayerPrefs.DeleteKey($"BossAI_{c}_{a}");   // khoa ban cu
        ResetProfile(); ClearEval();
        PlayerPrefs.DeleteKey("BossLevel");
        PlayerPrefs.Save();
        lastAct = -1; streak = 0;
    }

    void RequestReset()
    {
        if (Time.unscaledTime < resetConfirmUntil) { resetConfirmUntil = 0f; ResetAll(); }
        else resetConfirmUntil = Time.unscaledTime + 3f;
    }
    bool ResetPending { get { return Time.unscaledTime < resetConfirmUntil; } }

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>(); sr = GetComponent<SpriteRenderer>();
        baseScale = transform.localScale;
        rb.freezeRotation = true;
        if (rb.gravityScale < 2f) rb.gravityScale = 3f;
        var an = GetComponent<Animator>(); if (an != null) an.enabled = false;
        InitEval();
        if (resetOnPlay) ClearData();
        level = forceLevel > 0 ? forceLevel : Mathf.Max(1, PlayerPrefs.GetInt("BossLevel", 1));
        int k = level - 1;
        curMaxHealth = Mathf.Max(1, Mathf.RoundToInt(maxHealth * (1f + 0.4f * k)));
        curMoveSpeed = moveSpeed + Mathf.Min(3f, 0.5f * k);
        curAttackDamage = attackDamage + 2 * k;
        curCounterDamage = counterDamage + 3 * k;
        curWaveDamage = waveDamage + 2 * k;
        cdLevelMul = Mathf.Max(0.5f, Mathf.Pow(0.88f, k));
        Health = curMaxHealth;
        if (saveScores)
        {
            for (int c = 0; c < NCtx; c++)
                for (int a = 0; a < NAct; a++)
                {
                    score[c, a] = SafeFloat(PlayerPrefs.GetFloat(KScore + c + "_" + a, 0f));
                    visits[c, a] = Mathf.Max(0, PlayerPrefs.GetInt(KVisit + c + "_" + a, 0));
                }
            LoadProfile(); LoadEval();
        }
    }

    static float SafeFloat(float v, float fallback = 0f)
    {
        return (float.IsNaN(v) || float.IsInfinity(v)) ? fallback : v;
    }

    float SafeFps { get { return Mathf.Max(0.1f, fps); } }
    float SafeActionFps { get { return Mathf.Max(0.1f, actionFps); } }

    void Update()
    {
        var kb = Keyboard.current;
        if (kb != null && resetKey != Key.None && kb[resetKey].wasPressedThisFrame) RequestReset();

        if (state == State.Dead)
        {
            if (cleared && kb != null && (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame))
            {
                Time.timeScale = 1f;
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            }
            return;
        }
        if (pc == null)
        {
            pc = FindAnyObjectByType<playercontroller>();
            if (pc == null) return;
            player = pc.transform;
        }
        if (pc.IsDead)
        {
            if (state == State.Chase)
            {
                rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                Play(idleFrames, SafeFps * 0.6f, true);
                Animate();
            }
            return;
        }

        atkCd -= Time.deltaTime; dodgeCd -= Time.deltaTime; counterCd -= Time.deltaTime; chargeCd -= Time.deltaTime; waveCd -= Time.deltaTime; reactCd -= Time.deltaTime;
        ObservePlayer();

        if (state == State.Chase)
        {
            float dx = player.position.x - transform.position.x;
            float dist = Mathf.Abs(dx);
            facing = dx >= 0 ? 1 : -1;
            decisionTimer -= Time.deltaTime;

            bool threat = reactCd <= 0f && Arrow.TryGetThreat(transform, reactDistance);

            if (approachTimer > 0f)
            {
                approachTimer -= Time.deltaTime;
                if (dist <= attackRange) { approachTimer = 0f; FinishAction(true); decisionTimer = 0.1f; }
                else if (approachTimer <= 0f) FinishAction(approachStart - dist >= 2f);
            }

            if (threat || (decisionTimer <= 0f && approachTimer <= 0f))
            {
                Decide(threat, dist);
            }
            else if (approachTimer > 0f && dist > attackRange * 0.8f)
            {
                rb.linearVelocity = new Vector2(facing * curMoveSpeed * (Enraged ? 1.25f : 1f), rb.linearVelocity.y);
                Play(walkFrames, SafeFps, true);
            }
            else
            {
                float vx = 0f;
                if (keepPressure)                                   // khong dung yen: ep sat khi xa, lui nhe khi qua gan
                {
                    if (dist > attackRange * 1.1f) vx = facing * curMoveSpeed * 0.6f;
                    else if (dist < attackRange * 0.45f) vx = -facing * curMoveSpeed * 0.4f;
                }
                rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
                if (vx != 0f) Play(walkFrames, SafeFps, true); else Play(idleFrames, SafeFps * 0.6f, true);
            }
        }

        transform.localScale = new Vector3(Mathf.Abs(baseScale.x) * facing, baseScale.y, baseScale.z);
        Animate();
    }

    // =============== AI ===============
    int DistBand(float dist)
    {
        if (dist <= attackRange * 1.2f) return 0;          // gan
        if (dist <= attackRange * 3.5f) return 1;          // giua
        return 2;                                          // xa
    }

    int GetContext(bool threat, float dist)
    {
        int pa = Mathf.Clamp((int)pc.CurrentAction, 0, NPl - 1);
        return (((pa * NBand) + DistBand(dist)) * 2 + (threat ? 1 : 0)) * 2 + (Enraged ? 1 : 0);
    }

    static string CtxName(int ctx)
    {
        bool enr = ctx % 2 == 1; int r = ctx / 2; bool threat = r % 2 == 1; r /= 2;
        int band = r % NBand; int pa = r / NBand;
        return PlNames[Mathf.Clamp(pa, 0, PlNames.Length - 1)] + "/" + new[] { "Near", "Mid", "Far" }[band]
               + (threat ? "/Arrow" : "") + (enr ? "/Rage" : "");
    }

    void Decide(bool threat, float dist)
    {
        if (pending && pAct == BAct.Approach) { pending = false; approachTimer = 0f; }

        bool near = dist <= attackRange * 1.2f;
        if (!threat && near && atkCd > 0f) { decisionTimer = 0.2f; return; }

        int ctx = GetContext(threat, dist);
        var ok = new bool[NAct];
        if (threat) { ok[(int)BAct.Dodge] = dodgeCd <= 0f; ok[(int)BAct.Counter] = counterCd <= 0f; }
        else if (near) { ok[(int)BAct.Attack] = atkCd <= 0f; ok[(int)BAct.Dodge] = dodgeCd <= 0f; ok[(int)BAct.Counter] = counterCd <= 0f; }
        else
        {
            ok[(int)BAct.Approach] = true;
            ok[(int)BAct.Charge] = chargeCd <= 0f && dist > attackRange * 1.5f;
            ok[(int)BAct.Wave] = level >= 2 && waveCd <= 0f && dist > attackRange * 2f;
        }

        int a = Choose(ok, ctx);
        if (a < 0) { decisionTimer = 0.3f; return; }

        streak = (a == lastAct) ? streak + 1 : 0;           // dem so lan lap lai
        lastAct = a;
        rPa = Mathf.Clamp((int)pc.CurrentAction, 0, NPl - 1); rBand = DistBand(dist);
        respSeen = threat ? (int)PResp.Shoot : -1;              // co mui ten = nguoi choi vua ban
        respPX0 = player.position.x; respSide = Mathf.Sign(player.position.x - transform.position.x);
        visits[ctx, a]++;
        if (saveScores && !skipSave) PlayerPrefs.SetInt(KVisit + ctx + "_" + a, visits[ctx, a]);

        if (threat) reactCd = reactCooldown;
        pCtx = ctx; pAct = (BAct)a; pending = true; tookDamage = false;
        lastDecision = CtxName(ctx) + " -> " + ActNames[a];

        switch (pAct)
        {
            case BAct.Attack: attackLanded = false; StartCoroutine(AttackRoutine()); break;
            case BAct.Dodge: dodgeAvoided = false; StartCoroutine(DodgeRoutine()); break;
            case BAct.Counter: StartCoroutine(CounterRoutine()); break;
            case BAct.Approach: approachTimer = approachTime; approachStart = dist; break;
            case BAct.Charge: StartCoroutine(ChargeRoutine()); break;
            case BAct.Wave: StartCoroutine(WaveRoutine()); break;
        }
    }

    int Choose(bool[] ok, int ctx)
    {
        var valid = new List<int>();
        for (int i = 0; i < NAct; i++) if (ok[i]) valid.Add(i);
        if (valid.Count == 0) return -1;
        if (valid.Count == 1) return valid[0];
        if (Random.value < exploreRate) return valid[Random.Range(0, valid.Count)];

        int total = 0;
        foreach (int i in valid) total += Mathf.Max(0, visits[ctx, i]);
        float lnT = Mathf.Log(Mathf.Max(2f, total + 2f));

        float V(int i)
        {
            float v = SafeFloat(score[ctx, i]);                               // diem hoc duoc (EMA)
            v += ucbWeight * Mathf.Sqrt(lnT / (Mathf.Max(0, visits[ctx, i]) + 1f));  // thuong cho hanh dong it thu
            v += StyleBonus(i) + PredictBonus(i) + evalWeight * ExpectedEval(i, ctx); // loi danh + du doan
            if (i == lastAct) v -= repeatPenalty * Mathf.Min(streak + 1, 3);  // chong lap lai
            return SafeFloat(v);
        }
        float best = valid.Max(V);
        var top = valid.Where(i => V(i) >= best - 1e-4f).ToList();
        return top.Count > 0 ? top[Random.Range(0, top.Count)] : valid[Random.Range(0, valid.Count)];
    }

    void FinishAction(bool success, float bonus = 0f)
    {
        if (!pending) return;
        pending = false;
        float r = success ? 1f : -failPenalty * (pAct == BAct.Approach ? 0.4f : 1f);
        if (tookDamage) r -= damagePenalty;
        r += bonus;
        int resp = respSeen < 0 ? (int)PResp.Stay : respSeen;
        r += shapeWeight * Prior[(int)pAct, resp];               // danh gia theo phan ung cua nguoi choi
        LearnEval((int)pAct, resp, r);
        // trung binh truot: diem luon nam trong khoang thuc te va thich nghi khi nguoi choi doi cach choi
        score[pCtx, (int)pAct] = SafeFloat(score[pCtx, (int)pAct] + learnRate * (r - score[pCtx, (int)pAct]));
        if (saveScores && !skipSave) PlayerPrefs.SetFloat(KScore + pCtx + "_" + (int)pAct, score[pCtx, (int)pAct]);
        Debug.Log($"[Boss AI] {CtxName(pCtx)} / {pAct}: {(success ? "THANH CONG" : "that bai")} ({r:+0.00;-0.00}) -> diem = {score[pCtx, (int)pAct]:0.00}");
        decisionTimer = decisionInterval;
    }

    // =============== Danh gia hanh dong theo phan ung nguoi choi ===============
    static readonly string[] RespNames = { "dung yen", "lui xa", "nhay", "ban cung", "dash", "counter" };
    // Kien thuc khoi dau (boss khong phai hoc tu so 0). Se duoc ghi de dan bang evalV khi choi.
    //                                  Stay    Retreat Jump    Shoot   Dash    Counter
    static readonly float[,] Prior = {
        /* Attack   */ {  0.8f, -0.2f, -0.3f,  0.4f, -0.6f, -1.5f },
        /* Dodge    */ { -0.1f,  0.0f,  0.0f,  1.0f, -0.1f,  0.2f },
        /* Counter  */ { -0.4f, -0.3f, -0.3f,  1.0f, -0.3f, -0.3f },
        /* Approach */ {  0.3f, -0.4f,  0.0f, -0.3f,  0.0f,  0.0f },
        /* Charge   */ {  0.8f,  0.3f,  0.0f,  0.3f, -0.3f, -1.0f },
        /* Wave     */ {  0.7f,  0.5f, -0.2f,  0.2f, -0.8f, -1.0f },
    };

    static void Decode(int ctx, out int pa, out int band)
    {
        int r = ctx / 4;                                    // bo co mui ten + noi gian
        band = r % NBand; pa = r / NBand;
    }

    void InitEval()
    {
        for (int a = 0; a < NAct; a++)
            for (int r = 0; r < NResp; r++) { evalV[a, r] = Prior[a, r]; respA[a, r] = 0f; }
        System.Array.Clear(respN, 0, respN.Length);
        lastEval = "-";
    }

    void LoadEval()
    {
        for (int a = 0; a < NAct; a++)
            for (int r = 0; r < NResp; r++)
            {
                evalV[a, r] = SafeFloat(PlayerPrefs.GetFloat(KEval + a + "_" + r, Prior[a, r]), Prior[a, r]);
                respA[a, r] = Mathf.Max(0f, SafeFloat(PlayerPrefs.GetFloat(KRespA + a + "_" + r, 0f)));
            }
        for (int p = 0; p < NPl; p++) for (int b = 0; b < NBand; b++)
            for (int a = 0; a < NAct; a++) for (int r = 0; r < NResp; r++)
                respN[p, b, a, r] = Mathf.Max(0f, SafeFloat(PlayerPrefs.GetFloat(KResp + p + "_" + b + "_" + a + "_" + r, 0f)));
    }

    void ClearEval()
    {
        for (int p = 0; p < NPl; p++) for (int b = 0; b < NBand; b++)
            for (int a = 0; a < NAct; a++) for (int r = 0; r < NResp; r++)
                PlayerPrefs.DeleteKey(KResp + p + "_" + b + "_" + a + "_" + r);
        for (int a = 0; a < NAct; a++)
            for (int r = 0; r < NResp; r++) { PlayerPrefs.DeleteKey(KEval + a + "_" + r); PlayerPrefs.DeleteKey(KRespA + a + "_" + r); }
        InitEval();
    }

    // Trong luc boss dang thuc hien 1 hanh dong, ghi lai phan ung "manh nhat" cua nguoi choi
    void ObserveResponse()
    {
        if (pc == null || player == null) return;
        var act = pc.CurrentAction;
        int r = (int)PResp.Stay;
        if (act == playercontroller.PAction.Counter) r = (int)PResp.Counter;
        else if (act == playercontroller.PAction.Dash) r = (int)PResp.Dash;
        else if (act == playercontroller.PAction.Shoot) r = (int)PResp.Shoot;
        else if (act == playercontroller.PAction.Jump) r = (int)PResp.Jump;
        else if ((player.position.x - respPX0) * respSide > 0.8f) r = (int)PResp.Retreat;
        if (r > respSeen) respSeen = r;
    }

    // Gia tri ky vong cua hanh dong = tong P(phan ung | tinh huong, hanh dong) * gia tri(hanh dong, phan ung)
    float ExpectedEval(int act, int ctx)
    {
        int pa, band; Decode(ctx, out pa, out band);
        float n = 0f, nA = 0f;
        for (int r = 0; r < NResp; r++) { n += respN[pa, band, act, r]; nA += respA[act, r]; }
        float w = n / (n + 4f);                              // du lieu trong tinh huong nay cang nhieu cang tin
        float sum = 0f;
        for (int r = 0; r < NResp; r++)
        {
            float pCtx = n > 0f ? respN[pa, band, act, r] / n : 1f / NResp;
            float pAct = nA > 0f ? respA[act, r] / nA : 1f / NResp;
            sum += (w * pCtx + (1f - w) * pAct) * evalV[act, r];
        }
        return sum;
    }

    void LearnEval(int act, int resp, float r)
    {
        evalV[act, resp] += evalRate * (r - evalV[act, resp]);
        for (int k = 0; k < NResp; k++) { respN[rPa, rBand, act, k] *= 0.97f; respA[act, k] *= 0.99f; }   // quen dan
        respN[rPa, rBand, act, resp] += 1f; respA[act, resp] += 1f;
        lastEval = $"{ActNames[act]} vs nguoi choi {RespNames[resp]} -> {r:+0.00;-0.00}";
        if (saveScores && !skipSave)
        {
            PlayerPrefs.SetFloat(KEval + act + "_" + resp, evalV[act, resp]);
            for (int k = 0; k < NResp; k++)
            {
                PlayerPrefs.SetFloat(KResp + rPa + "_" + rBand + "_" + act + "_" + k, respN[rPa, rBand, act, k]);
                PlayerPrefs.SetFloat(KRespA + act + "_" + k, respA[act, k]);
            }
        }
    }

    // =============== Hoc loi danh nguoi choi ===============
    float Confidence { get { return Mathf.Clamp01(observed / 15f) * styleWeight; } }

    void ObservePlayer()
    {
        if (pc == null || player == null) return;
        float dt = Time.deltaTime;
        float a = 1f - Mathf.Exp(-profileRate * dt);
        int pa = Mathf.Clamp((int)pc.CurrentAction, 0, NPl - 1);
        for (int i = 0; i < share.Length; i++) share[i] = Mathf.Lerp(share[i], i == pa ? 1f : 0f, a);
        float dist = Mathf.Abs(player.position.x - transform.position.x);
        farShare = Mathf.Lerp(farShare, dist > attackRange * 1.5f ? 1f : 0f, a);
        observed += dt;
        if (pending) ObserveResponse();

        if (pa != lastPA)                                   // ghi nhan chuyen trang thai cua nguoi choi
        {
            for (int j = 0; j < NPl; j++) trans[lastPA, j] *= transDecay;
            trans[lastPA, pa] += 1f;
            lastPA = pa;
        }

        if (watching)
        {
            watchTimer -= dt;
            var act = pc.CurrentAction;
            if (act == playercontroller.PAction.Counter) sawCounter = true;
            else if (act == playercontroller.PAction.Dash) sawDash = true;
            else if (act == playercontroller.PAction.Jump) sawJump = true;
            if (watchTimer <= 0f) EndWatch();
        }
        saveTimer -= dt;
        if (saveTimer <= 0f) { if (saveScores) SaveProfile(); saveTimer = 3f; }
    }

    void StartWatch() { watching = true; watchTimer = 0.7f; sawCounter = sawDash = sawJump = false; }

    void EndWatch()
    {
        watching = false;
        int cat = sawCounter ? 0 : sawDash ? 1 : sawJump ? 2 : 3;
        rCounter = Mathf.Lerp(rCounter, cat == 0 ? 1f : 0f, reactionAlpha);
        rDash = Mathf.Lerp(rDash, cat == 1 ? 1f : 0f, reactionAlpha);
        rJump = Mathf.Lerp(rJump, cat == 2 ? 1f : 0f, reactionAlpha);
        Debug.Log($"[Boss hoc] Khi bi danh nguoi choi: {(new[] { "COUNTER", "DASH", "NHAY", "khong ne" })[cat]}  " +
                  $"(counter {rCounter:P0}, dash {rDash:P0}, nhay {rJump:P0})");
    }

    // Xac suat nguoi choi chuyen sang hanh dong `target` ngay sau hanh dong hien tai
    float NextProb(int target, out float certainty)
    {
        float row = 0f;
        for (int j = 0; j < NPl; j++) row += trans[lastPA, j];
        certainty = Mathf.Clamp01(row / 10f);
        return (trans[lastPA, target] + 0.1f) / (row + 0.6f);
    }

    float PredictBonus(int act)
    {
        if (predictWeight <= 0f) return 0f;
        float cert;
        float pCounter = NextProb((int)playercontroller.PAction.Counter, out cert);
        float pDash = NextProb((int)playercontroller.PAction.Dash, out cert);
        float pShoot = NextProb((int)playercontroller.PAction.Shoot, out cert);
        float w = predictWeight * cert;
        switch ((BAct)act)
        {
            case BAct.Attack: return -1.5f * w * pCounter;     // sap counter -> dung chem bua
            case BAct.Counter: return 1.0f * w * pShoot;       // sap ban -> do
            case BAct.Dodge: return 1.0f * w * pShoot;
            case BAct.Wave: return -1.0f * w * pDash;          // sap dash -> song kiem vo ich
            case BAct.Charge: return -0.5f * w * pCounter;
        }
        return 0f;
    }

    float StyleBonus(int act)
    {
        float c = Confidence;
        float shoot = Mathf.Clamp01(share[(int)playercontroller.PAction.Shoot] * 3f);
        switch ((BAct)act)
        {
            case BAct.Attack: return c * 1f * (1f - rCounter);
            case BAct.Dodge: return c * 2f * shoot;
            case BAct.Counter: return c * 1f * shoot;
            case BAct.Approach: return c * 1f * farShare;
            case BAct.Charge: return c * 2f * farShare;
            case BAct.Wave: return c * 2f * farShare;
        }
        return 0f;
    }

    string ProfileText()
    {
        string t = $"Loi danh: Ban {share[4] * 100:0}%  Dash {share[3] * 100:0}%  Counter {share[5] * 100:0}%  Dung xa {farShare * 100:0}%";
        t += $"\nKhi bi danh: Counter {rCounter * 100:0}%  Dash {rDash * 100:0}%  Nhay {rJump * 100:0}%";
        var adapt = new List<string>();
        if (Confidence > 0.3f)
        {
            if (rCounter > 0.25f) adapt.Add("gia vo de pha counter");
            if (rDash > 0.25f || rJump > 0.25f) adapt.Add("chem rong hon");
            if (share[4] > 0.15f) adapt.Add("uu tien ne/do mui ten");
            if (farShare > 0.5f) adapt.Add("ep sat nguoi choi");
        }
        t += "\nBoss thich nghi: " + (adapt.Count > 0 ? string.Join(", ", adapt) : (Confidence < 0.3f ? "dang quan sat..." : "chua can"));
        t += "\nQuyet dinh gan nhat: " + lastDecision;
        t += "\nDanh gia: " + lastEval;
        float wv = 99f; int wa = 0, wr = 0;
        for (int a = 0; a < NAct; a++)
            for (int r = 0; r < NResp; r++)
                if (respA[a, r] > 2f && evalV[a, r] < wv) { wv = evalV[a, r]; wa = a; wr = r; }
        if (wv < 99f) t += $"\nBi bat bai: {ActNames[wa]} khi nguoi choi {RespNames[wr]} ({wv:0.00})";
        return t;
    }

    void SaveProfile()
    {
        if (skipSave) return;
        for (int i = 0; i < share.Length; i++) PlayerPrefs.SetFloat("BossProf_share" + i, share[i]);
        for (int i = 0; i < NPl; i++) for (int j = 0; j < NPl; j++) PlayerPrefs.SetFloat($"BossProf_t{i}_{j}", trans[i, j]);
        PlayerPrefs.SetFloat("BossProf_far", farShare); PlayerPrefs.SetFloat("BossProf_rC", rCounter);
        PlayerPrefs.SetFloat("BossProf_rD", rDash); PlayerPrefs.SetFloat("BossProf_rJ", rJump);
        PlayerPrefs.SetFloat("BossProf_obs", observed);
    }

    void LoadProfile()
    {
        for (int i = 0; i < share.Length; i++) share[i] = Mathf.Clamp01(SafeFloat(PlayerPrefs.GetFloat("BossProf_share" + i, 0f)));
        for (int i = 0; i < NPl; i++) for (int j = 0; j < NPl; j++) trans[i, j] = Mathf.Max(0f, SafeFloat(PlayerPrefs.GetFloat($"BossProf_t{i}_{j}", 0f)));
        farShare = Mathf.Clamp01(SafeFloat(PlayerPrefs.GetFloat("BossProf_far", 0f)));
        rCounter = Mathf.Clamp01(SafeFloat(PlayerPrefs.GetFloat("BossProf_rC", 0f)));
        rDash = Mathf.Clamp01(SafeFloat(PlayerPrefs.GetFloat("BossProf_rD", 0f)));
        rJump = Mathf.Clamp01(SafeFloat(PlayerPrefs.GetFloat("BossProf_rJ", 0f)));
        observed = Mathf.Max(0f, SafeFloat(PlayerPrefs.GetFloat("BossProf_obs", 0f)));
    }

    void ResetProfile()
    {
        for (int i = 0; i < share.Length; i++) { share[i] = 0f; PlayerPrefs.DeleteKey("BossProf_share" + i); }
        for (int i = 0; i < NPl; i++) for (int j = 0; j < NPl; j++) { trans[i, j] = 0f; PlayerPrefs.DeleteKey($"BossProf_t{i}_{j}"); }
        farShare = rCounter = rDash = rJump = observed = 0f;
        foreach (var k in new[] { "far", "rC", "rD", "rJ", "obs" }) PlayerPrefs.DeleteKey("BossProf_" + k);
    }

    void OnDestroy()
    {
        if (saveScores && !skipSave)
        {
            SaveProfile();
            PlayerPrefs.Save();
        }
    }

    // =============== Animation ===============
    void Play(Sprite[] f, float rate, bool loop)
    {
        if (f == null || f.Length == 0) return;
        if (f != anim) { anim = f; animT = 0f; }
        animFps = rate; animLoop = loop;
    }

    void Animate()
    {
        if (anim == null || anim.Length == 0 || sr == null) return;
        animT += Time.deltaTime;
        int i = (int)(animT * animFps);
        i = animLoop ? i % anim.Length : Mathf.Min(i, anim.Length - 1);
        if (anim[i] != null) sr.sprite = anim[i];
    }

    void Show(Sprite[] f, int i)
    {
        if (f == null || f.Length == 0 || sr == null) return;
        anim = null;
        var s = f[Mathf.Min(i, f.Length - 1)];
        if (s != null) sr.sprite = s;
    }

    // =============== Danh combo ===============
    IEnumerator AttackRoutine()
    {
        state = State.Attack;
        attackLanded = false;
        float safeAFps = SafeActionFps;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        StartWatch();
        float rad = hitRadius * (1f + 0.3f * rDash * Confidence + 0.3f * rJump * Confidence);
        Play(comboFrames, safeAFps, false);
        sr.color = new Color(1f, 0.85f, 0.75f, 1f);
        Fx.Ring(transform.position + Vector3.up * 0.3f, new Color(1f, 0.35f, 0.2f, 0.85f), 1.3f, 0.22f);
        yield return new WaitForSeconds(2f / safeAFps);
        float feint = Mathf.Lerp(0f, maxFeint, Mathf.Clamp01(rCounter * 1.5f)) * Confidence;
        feint *= Random.Range(0.5f, 1.2f);                    // ngau nhien hoa thoi gian gia vo -> nguoi choi kho bat nhip
        if (feint > 0.05f)
        {
            Show(comboFrames, 1);
            yield return new WaitForSeconds(feint);
            Play(comboFrames, safeAFps, false); animT = 1.5f / safeAFps;
        }
        sr.color = Color.white;
        rb.linearVelocity = new Vector2(facing * lungeSpeed, rb.linearVelocity.y);
        Fx.Dust(transform.position, -facing);
        if (HitPlayer(curAttackDamage, rad)) { attackLanded = true; Fx.Shake(0.15f, 0.1f); }
        yield return new WaitForSeconds(2f / safeAFps);
        if (HitPlayer(curAttackDamage, rad)) { attackLanded = true; Fx.Shake(0.15f, 0.1f); }
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        yield return new WaitForSeconds(2.5f / safeAFps);
        atkCd = attackCooldown * CdMul;
        FinishAction(attackLanded);
        state = State.Chase;
    }

    bool HitPlayer(int dmg, float radius)
    {
        bool hit = false;
        Vector2 c = (Vector2)transform.position + new Vector2(hitOffset.x * facing, hitOffset.y);
        foreach (var h in Physics2D.OverlapCircleAll(c, radius))
        {
            var p = h.GetComponentInParent<playercontroller>();
            if (p != null)
            {
                if (p.TakeHit(dmg, transform))
                {
                    Fx.Burst(p.transform.position + Vector3.up * 1f, new Color(1f, .25f, .25f), 10, 5f, .4f);
                    hit = true;
                }
            }
        }
        return hit;
    }

    // =============== Lao toi (pha the kite) ===============
    IEnumerator ChargeRoutine()
    {
        state = State.Attack; chargeCd = chargeCooldown * CdMul;
        Fx.Dust(transform.position, -facing);
        Fx.Ring(transform.position + Vector3.up * 1f, new Color(1f, .4f, .4f, .8f), 1.5f, .3f);
        Play(walkFrames, SafeFps * 2.5f, true);
        float t = 0f, ghost = 0f;
        while (t < 0.45f)
        {
            if (player == null) { rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y); FinishAction(false); state = State.Chase; yield break; }
            t += Time.deltaTime;
            float dx = player.position.x - transform.position.x;
            facing = dx >= 0 ? 1 : -1;
            if (Mathf.Abs(dx) <= attackRange * 0.9f) break;
            rb.linearVelocity = new Vector2(facing * chargeSpeed, rb.linearVelocity.y);
            ghost -= Time.deltaTime;
            if (ghost <= 0f) { SpawnGhost(); ghost = 0.04f; }
            yield return null;
        }
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        bool near = player != null && Mathf.Abs(player.position.x - transform.position.x) <= attackRange * 1.2f;
        FinishAction(near);
        if (near && atkCd <= 0.4f) { atkCd = 0f; StartCoroutine(AttackRoutine()); yield break; }
        state = State.Chase;
    }

    // =============== Song kiem (mo khoa tu man 2) ===============
    IEnumerator WaveRoutine()
    {
        state = State.Attack; waveCd = waveCooldown * CdMul; waveHit = false;
        float safeAFps = SafeActionFps;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        Play(comboFrames, safeAFps, false);
        Fx.Ring(transform.position + Vector3.up * 0.3f, new Color(1f, 0.25f, 0.35f, 0.9f), 1.6f, 0.25f);
        yield return new WaitForSeconds(2f / safeAFps);
        var w = BossWave.Spawn(transform, transform.position + new Vector3(facing * 1.4f, 0.2f, 0f), facing, waveSpeed, curWaveDamage, this);
        Fx.Shake(0.1f, 0.08f);
        yield return new WaitForSeconds(2f / safeAFps);
        Play(idleFrames, SafeFps * 0.6f, true);
        float t = 0f;
        while (w != null && t < 1.5f) { t += Time.deltaTime; yield return null; }
        FinishAction(waveHit);
        state = State.Chase;
    }

    public void OnWaveHit(bool landed) { if (landed) waveHit = true; }

    // =============== Dash ne ===============
    IEnumerator DodgeRoutine()
    {
        state = State.Dodge; dodgeCd = dodgeCooldown * CdMul;
        float safeAFps = SafeActionFps;
        Play(dodgeFrames, safeAFps, false);
        int dir = -facing;
        Fx.Dust(transform.position, dir);
        Fx.Ring(transform.position + Vector3.up * 0.3f, new Color(.5f, .8f, 1f, .8f), 1.5f, .3f);
        float t = 0f, ghost = 0f, dur = 6f / safeAFps;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        while (t < dur)
        {
            t += Time.deltaTime;
            invulnerable = t >= 2f / safeAFps && t < 4f / safeAFps;
            float vx = 0f;
            if (t >= 1f / safeAFps && t < 4f / safeAFps) vx = dir * dodgeSpeed;
            else if (t >= 4f / safeAFps && t < 5f / safeAFps) vx = dir * dodgeSpeed * 0.3f;
            rb.linearVelocity = new Vector2(vx, rb.linearVelocity.y);
            sr.color = invulnerable ? new Color(0.75f, 0.9f, 1f, 0.9f) : Color.white;
            ghost -= Time.deltaTime;
            if (vx != 0f && ghost <= 0f) { SpawnGhost(); ghost = 0.04f; }
            yield return null;
        }
        invulnerable = false; sr.color = Color.white;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        Fx.Dust(transform.position, dir);
        FinishAction(dodgeAvoided);
        state = State.Chase;
    }

    void SpawnGhost()
    {
        if (sr == null || sr.sprite == null) return;
        var g = new GameObject("BossGhost");
        g.transform.SetPositionAndRotation(transform.position, transform.rotation);
        g.transform.localScale = transform.localScale;
        var s = g.AddComponent<SpriteRenderer>();
        s.sprite = sr.sprite; s.sortingLayerID = sr.sortingLayerID; s.sortingOrder = sr.sortingOrder - 1;
        s.color = new Color(1f, 0.3f, 0.4f, 0.4f);
        Destroy(g, 0.18f);
    }

    // =============== Phan don ===============
    IEnumerator CounterRoutine()
    {
        state = State.Counter; counterOpen = true; parried = false;
        counterCd = counterCooldown * CdMul;
        Fx.Warn(transform, 2.1f, counterHold);
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        float t = 0f;
        while (t < counterHold && !parried)
        {
            Show(counterFrames, t < 0.1f ? 0 : 1);
            t += Time.deltaTime;
            yield return null;
        }
        counterOpen = false;

        if (!parried)
        {
            Show(counterFrames, 0);
            yield return new WaitForSeconds(0.35f);
            atkCd = 0.4f;
            FinishAction(false);
            state = State.Chase;
            yield break;
        }

        invulnerable = true;
        Fx.Spark(transform.position + new Vector3(facing * 1.6f, 1.8f, 0f));
        Fx.HitStop(0.08f); Fx.Shake(0.12f, 0.12f);
        if (player != null) facing = player.position.x >= transform.position.x ? 1 : -1;
        Show(counterFrames, 2);
        yield return new WaitForSeconds(0.12f);
        Show(counterFrames, 3);
        yield return new WaitForSeconds(0.12f);
        Show(counterFrames, 4);
        rb.linearVelocity = new Vector2(facing * counterLunge, rb.linearVelocity.y);
        Fx.Dust(transform.position, -facing);
        yield return new WaitForSeconds(0.08f);
        bool landed = HitPlayer(curCounterDamage, hitRadius * 1.4f);
        if (landed) { Fx.Shake(0.3f, 0.2f); Fx.HitStop(0.06f); }
        yield return new WaitForSeconds(0.1f);
        Show(counterFrames, 5);
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        yield return new WaitForSeconds(0.2f);
        invulnerable = false; atkCd = 1f;
        FinishAction(true, landed ? 1f : 0f);
        state = State.Chase;
    }

    // =============== Bi nguoi choi phan don ===============
    public void GetParried(Transform by)
    {
        if (state == State.Dead) return;
        StopAllCoroutines();
        flashCo = null;
        invulnerable = false; counterOpen = false; parried = false; approachTimer = 0f;
        sr.color = Color.white;
        rb.linearVelocity = Vector2.zero;
        if (pending) { tookDamage = false; respSeen = (int)PResp.Counter; FinishAction(false); }
        Fx.Ring(transform.position + Vector3.up * 1.5f, new Color(1f, .9f, .4f, .9f), 2f, .35f);
        StartCoroutine(StunRoutine());
    }

    IEnumerator StunRoutine()
    {
        state = State.Hurt;
        stunned = true;
        Play(hurtFrames, SafeActionFps * 0.5f, false);
        sr.color = new Color(1f, 0.9f, 0.5f);
        yield return new WaitForSeconds(parryStun);
        stunned = false;
        sr.color = Color.white;
        decisionTimer = 0.4f;
        state = State.Chase;
    }

    // =============== Nhan sat thuong ===============
    public void TakeDamage(int dmg, Transform src)
    {
        if (state == State.Dead) return;
        if (invulnerable)
        {
            if (state == State.Dodge) dodgeAvoided = true;
            return;
        }

        float srcDx = src != null ? (src.position.x - transform.position.x) : 0f;
        if (src != null && Mathf.Abs(srcDx) > 0.01f) lastHitDir = Mathf.Sign(-srcDx);

        bool inFront = src == null || Mathf.Abs(srcDx) < 0.25f || Mathf.Sign(srcDx) == facing;
        if (state == State.Counter && counterOpen && inFront) { parried = true; return; }

        Health = Mathf.Max(0, Health - dmg);
        tookDamage = true;
        Fx.Burst(transform.position + Vector3.up * 1.6f, new Color(1f, .3f, .35f), 8, 4f, .35f);

        if (pending && pAct == BAct.Approach) { approachTimer = 0f; FinishAction(false); }

        if (Health <= 0)
        {
            StopAllCoroutines();
            flashCo = null;
            counterOpen = false;
            parried = false;
            stunned = false;
            approachTimer = 0f;
            pending = false;
            StartCoroutine(DieRoutine());
            return;
        }
        if (state == State.Chase) StartCoroutine(HurtRoutine());
        else
        {
            if (flashCo != null) StopCoroutine(flashCo);
            flashCo = StartCoroutine(FlashRoutine());
        }
    }

    IEnumerator HurtRoutine()
    {
        state = State.Hurt;
        float safeAFps = SafeActionFps;
        Play(hurtFrames, safeAFps, false);
        sr.color = new Color(1f, 0.6f, 0.6f);
        rb.linearVelocity = new Vector2(lastHitDir * 3f, 2f);
        yield return new WaitForSeconds(4f / safeAFps);
        sr.color = Color.white;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
        decisionTimer = 0.3f;
        state = State.Chase;
    }

    IEnumerator FlashRoutine()
    {
        sr.color = new Color(1f, 0.6f, 0.6f);
        yield return new WaitForSeconds(0.08f);
        if (state == State.Dodge && invulnerable) sr.color = new Color(0.75f, 0.9f, 1f, 0.9f);
        else if (stunned) sr.color = new Color(1f, 0.9f, 0.5f);
        else sr.color = Color.white;
        flashCo = null;
    }

    IEnumerator DieRoutine()
    {
        state = State.Dead; invulnerable = true;
        Fx.Burst(transform.position + Vector3.up * 1.5f, new Color(1f, .3f, .35f), 40, 8f, .9f, .18f, 8f);
        Fx.Ring(transform.position + Vector3.up * 1.5f, new Color(1f, .5f, .5f, .9f), 3.5f, .6f);
        Fx.Shake(0.4f, 0.4f); Fx.HitStop(0.12f);
        Show(hurtFrames, 2);
        rb.linearVelocity = Vector2.zero;
        float t = 0f;
        while (t < 1.5f)
        {
            t += Time.deltaTime;
            sr.color = new Color(1f, 0.6f, 0.6f, 1f - t / 1.5f);
            yield return null;
        }
        sr.enabled = false;
        foreach (var c in GetComponentsInChildren<Collider2D>()) c.enabled = false;
        rb.simulated = false;
        cleared = true;
        PlayerPrefs.SetInt("BossLevel", level + 1);
        if (saveScores) SaveProfile();
        PlayerPrefs.Save();
    }

    // =============== UI ===============
    void OnGUI()
    {
        // Nut reset (luon hien): bam 2 lan de xac nhan
        string label = ResetPending ? "BAM LAI DE XOA HET!" : "Reset AI (" + resetKey + ")";
        GUI.color = ResetPending ? new Color(1f, 0.5f, 0.4f) : Color.white;
        if (GUI.Button(new Rect(Screen.width - 190, 10, 180, 28), label)) RequestReset();
        GUI.color = Color.white;

        if (state == State.Dead)
        {
            if (!cleared) return;
            if (bigStyle == null) bigStyle = new GUIStyle(GUI.skin.label) { fontSize = 28, alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
            if (smStyle == null) smStyle = new GUIStyle(GUI.skin.label) { fontSize = 16, alignment = TextAnchor.MiddleCenter };
            float cy = Screen.height * 0.35f;
            GUI.Label(new Rect(0, cy, Screen.width, 44), "QUA MAN " + level + "!", bigStyle);
            GUI.Label(new Rect(0, cy + 46, Screen.width, 28), "Boss man " + (level + 1) + " manh hon va nho cach danh cua ban.", smStyle);
            GUI.Label(new Rect(0, cy + 74, Screen.width, 28), "Nhan ENTER de sang man " + (level + 1), smStyle);
            return;
        }
        float w = Mathf.Min(400f, Screen.width * 0.5f), h = 18f;
        var r = new Rect((Screen.width - w) / 2f, 28f, w, h);
        int safeMaxHp = Mathf.Max(1, curMaxHealth);
        GUI.color = Color.black; GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = Enraged ? new Color(1f, 0.45f, 0.1f) : new Color(0.85f, 0.15f, 0.2f);
        GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, (w - 4) * Mathf.Clamp01((float)Health / safeMaxHp), h - 4), Texture2D.whiteTexture);
        GUI.color = Color.white;
        GUI.Label(new Rect(r.x, r.y - 20, w, 20), "BOSS  Man " + level + (Enraged ? "  (NOI GIAN)" : "") + "   " + Mathf.Max(0, Health) + "/" + safeMaxHp);

        if (showDebug) GUI.Label(new Rect(10, 10, 520, 140), ProfileText());
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position + new Vector3(hitOffset.x * facing, hitOffset.y, 0f), hitRadius);
    }
}
