using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(Rigidbody2D), typeof(Collider2D), typeof(SpriteRenderer))]
public class playercontroller : MonoBehaviour
{
    enum State { Normal, Dash, Attack, Counter }
    public enum PAction { Idle, Run, Jump, Dash, Shoot, Counter }

    [Header("Chi so")]
    public int maxHealth = 100;
    public int health = 100;
    [SerializeField] private float hitInvulTime = 0.8f;      // bat tu sau khi bi danh

    [Header("Di chuyen")]
    [SerializeField] private float movespeed = 5f;
    [SerializeField] private float jumpForce = 12f;

    [Header("Dash (Left Shift) - dash xuyen qua boss")]
    [SerializeField] private float dashSpeed = 16f;
    [SerializeField] private float dashTime = 0.28f;
    [SerializeField] private float dashCooldown = 0.6f;

    [Header("Ban cung (J)")]
    [SerializeField] private float arrowSpeed = 14f;
    [SerializeField] private int shootFrame = 6;
    [SerializeField] private Vector2 firePixelOffset = new Vector2(14, 4);

    [Header("Phan don (K)")]
    [SerializeField] private float counterWindow = 0.35f;    // thoi gian do don
    [SerializeField] private int counterDamage = 25;
    [SerializeField] private float counterCooldown = 1.2f;

    [Header("Animation: keo cac frame Archer_xxx_Right vao")]
    [SerializeField] private Sprite[] idleFrames;
    [SerializeField] private Sprite[] runFrames;
    [SerializeField] private Sprite[] jumpFrames;
    [SerializeField] private Sprite[] dashFrames;
    [SerializeField] private Sprite[] attackFrames;
    [SerializeField] private Sprite[] counterFrames;
    [SerializeField] private Sprite[] hurtFrames;
    [SerializeField] private Sprite[] deathFrames;
    [SerializeField] private float idleFps = 8f;
    [SerializeField] private float runFps = 12f;
    [SerializeField] private float actionFps = 18f;

    State state = State.Normal;
    Rigidbody2D rb; Collider2D col; SpriteRenderer sr;
    readonly ContactPoint2D[] contacts = new ContactPoint2D[8];
    int facing = 1; Vector3 baseScale; float baseGravity;
    float dashCd, counterCdT, stateTimer, ghostTimer, animTime, invulUntil, hurtTimer, landTimer;
    bool canAirDash = true, shot, lastGrounded, dead, counterOpen, parried;
    Transform parriedSrc;
    Sprite[] currentAnim; Sprite arrowSprite;
    readonly List<Collider2D> bossCols = new List<Collider2D>();
    bool passing;
    GUIStyle smallStyle;

    public bool IsDead { get { return dead; } }

    public PAction CurrentAction
    {
        get
        {
            if (state == State.Counter) return PAction.Counter;
            if (state == State.Dash) return PAction.Dash;
            if (state == State.Attack) return PAction.Shoot;
            if (!lastGrounded) return PAction.Jump;
            if (rb != null && Mathf.Abs(rb.linearVelocity.x) > 0.1f) return PAction.Run;
            return PAction.Idle;
        }
    }

#if UNITY_EDITOR
    [ContextMenu("Auto Fill Sprites (Archer)")]
    void AutoFill()
    {
        idleFrames = LoadFrames("Idle"); runFrames = LoadFrames("Run"); jumpFrames = LoadFrames("Jump");
        dashFrames = LoadFrames("Dash"); attackFrames = LoadFrames("Attack"); counterFrames = LoadFrames("Counter");
        hurtFrames = LoadFrames("Hurt"); deathFrames = LoadFrames("Death");
        UnityEditor.EditorUtility.SetDirty(this);
        Debug.Log($"Da dien sprite: Idle {idleFrames.Length}, Run {runFrames.Length}, Jump {jumpFrames.Length}, " +
                  $"Dash {dashFrames.Length}, Attack {attackFrames.Length}, Counter {counterFrames.Length}, " +
                  $"Hurt {hurtFrames.Length}, Death {deathFrames.Length}");
    }
    Sprite[] LoadFrames(string action)
    {
        var g = UnityEditor.AssetDatabase.FindAssets("Archer_" + action + "_Right t:Texture2D");
        if (g.Length == 0) { Debug.LogWarning("Khong thay file Archer_" + action + "_Right"); return new Sprite[0]; }
        var p = UnityEditor.AssetDatabase.GUIDToAssetPath(g[0]);
        var arr = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()
                  .OrderBy(s => s.name.Length).ThenBy(s => s.name).ToArray();
        if (arr.Length == 0) Debug.LogWarning(action + ": chua cat sprite (Multiple, Slice 64x64)");
        return arr;
    }
#endif

    void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        col = GetComponent<Collider2D>();
        sr = GetComponent<SpriteRenderer>();
        baseScale = transform.localScale;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        if (rb.gravityScale < 2f) rb.gravityScale = 3f;
        baseGravity = rb.gravityScale;
        health = maxHealth;
        var an = GetComponent<Animator>();
        if (an != null) an.enabled = false;
        if (attackFrames == null || attackFrames.Length == 0)
            Debug.LogWarning("Chua gan Attack Frames nen se khong thay hanh dong ban cung!");
    }

    void Update()
    {
        var kb = Keyboard.current; if (kb == null) return;

        if (dead)
        {
            Animate(deathFrames, Mathf.Max(0.1f, runFps * 0.85f), false);
            if (kb.rKey.wasPressedThisFrame)
            {
                Time.timeScale = 1f;
                UnityEngine.SceneManagement.SceneManager.LoadScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene().name);
            }
            return;
        }

        float safeActionFps = Mathf.Max(0.1f, actionFps);
        dashCd -= Time.deltaTime; counterCdT -= Time.deltaTime;
        if (hurtTimer > 0f) hurtTimer -= Time.deltaTime;
        if (landTimer > 0f) landTimer -= Time.deltaTime;
        bool grounded = IsGrounded();
        if (grounded && !lastGrounded) landTimer = 0.09f;
        lastGrounded = grounded;
        if (grounded) canAirDash = true;
        if (passing && state != State.Dash) TryEndPassThrough();

        switch (state)
        {
            case State.Normal:
                float move = 0f;
                if (kb.aKey.isPressed || kb.leftArrowKey.isPressed) move -= 1f;
                if (kb.dKey.isPressed || kb.rightArrowKey.isPressed) move += 1f;
                rb.linearVelocity = new Vector2(move * movespeed, rb.linearVelocity.y);
                if (move != 0) facing = move > 0 ? 1 : -1;

                if (kb.spaceKey.wasPressedThisFrame && grounded)
                    rb.linearVelocity = new Vector2(rb.linearVelocity.x, jumpForce);

                if (kb.leftShiftKey.wasPressedThisFrame && dashCd <= 0f && (grounded || canAirDash))
                {
                    if (!grounded) canAirDash = false;
                    state = State.Dash; stateTimer = dashTime; ghostTimer = 0f; currentAnim = null;
                    rb.gravityScale = 0f;
                    BeginPassThrough();
                }
                else if (kb.kKey.wasPressedThisFrame && counterCdT <= 0f)
                {
                    StartCoroutine(CounterRoutine());
                }
                else if (kb.jKey.wasPressedThisFrame)
                {
                    state = State.Attack; stateTimer = 0f; shot = false; currentAnim = null;
                }
                break;

            case State.Dash:
                stateTimer -= Time.deltaTime;
                rb.linearVelocity = new Vector2(facing * dashSpeed, 0f);
                ghostTimer -= Time.deltaTime;
                if (ghostTimer <= 0f) { SpawnGhost(); ghostTimer = 0.04f; }
                if (stateTimer <= 0f)
                {
                    rb.gravityScale = baseGravity; dashCd = dashCooldown; state = State.Normal;
                }
                break;

            case State.Attack:
                stateTimer += Time.deltaTime;
                if (grounded) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                if (!shot && stateTimer >= shootFrame / safeActionFps) { Shoot(); shot = true; }
                float dur = (attackFrames != null && attackFrames.Length > 0) ? attackFrames.Length / safeActionFps : 0.43f;
                if (stateTimer >= dur) state = State.Normal;
                break;

            case State.Counter:
                if (grounded) rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);
                break;
        }

        transform.localScale = new Vector3(Mathf.Abs(baseScale.x) * facing, baseScale.y, baseScale.z);
        UpdateAnimation(grounded);
    }

    // ---------- Dash xuyen qua boss ----------
    void BeginPassThrough()
    {
        if (col == null) return;
        EndPassThroughImmediate();
        foreach (var b in FindObjectsByType<BossController>())
        {
            if (b == null || b.IsDead) continue;
            foreach (var c in b.GetComponentsInChildren<Collider2D>())
                if (c != null && c.enabled) bossCols.Add(c);
        }
        foreach (var c in bossCols) if (c != null) Physics2D.IgnoreCollision(col, c, true);
        passing = bossCols.Count > 0;
    }

    void TryEndPassThrough()
    {
        if (col == null) { bossCols.Clear(); passing = false; return; }
        foreach (var c in bossCols)                       // con dang dung trong nguoi boss thi chua bat lai va cham
            if (c != null && c.enabled && c.gameObject.activeInHierarchy && c.bounds.Intersects(col.bounds)) return;
        EndPassThroughImmediate();
    }

    void EndPassThroughImmediate()
    {
        if (col != null)
            foreach (var c in bossCols) if (c != null) Physics2D.IgnoreCollision(col, c, false);
        bossCols.Clear();
        passing = false;
    }

    void OnDisable()
    {
        EndPassThroughImmediate();
        if (rb != null && baseGravity > 0f) rb.gravityScale = baseGravity;
    }

    void OnDestroy()
    {
        if (arrowSprite != null)
        {
            if (arrowSprite.texture != null) Destroy(arrowSprite.texture);
            Destroy(arrowSprite);
            arrowSprite = null;
        }
    }

    // ---------- Phan don ----------
    void ShowFrame(Sprite[] f, int i)
    {
        if (f == null || f.Length == 0 || sr == null) return;
        currentAnim = null;
        var s = f[Mathf.Min(i, f.Length - 1)];
        if (s != null) sr.sprite = s;
    }

    IEnumerator CounterRoutine()
    {
        state = State.Counter; counterOpen = true; parried = false; parriedSrc = null;
        counterCdT = counterCooldown;
        rb.linearVelocity = new Vector2(0f, rb.linearVelocity.y);

        float t = 0f;
        while (t < counterWindow && !parried)
        {
            ShowFrame(counterFrames, t < 0.1f ? 0 : 1);      // the do
            t += Time.deltaTime;
            yield return null;
        }
        counterOpen = false;

        if (!parried)                                         // khong ai danh -> ho hang ngan
        {
            ShowFrame(counterFrames, 0);
            yield return new WaitForSeconds(0.25f);
            state = State.Normal;
            yield break;
        }

        invulUntil = Time.time + 0.7f;
        if (parriedSrc != null) facing = parriedSrc.position.x >= transform.position.x ? 1 : -1;
        Fx.Spark(transform.position + new Vector3(facing * 0.9f, 1.2f, 0f));
        Fx.HitStop(0.08f); Fx.Shake(0.12f, 0.12f);
        ShowFrame(counterFrames, 2);                          // tia loe
        yield return new WaitForSeconds(0.1f);
        ShowFrame(counterFrames, 3);                          // gong cung
        yield return new WaitForSeconds(0.1f);
        ShowFrame(counterFrames, 4);                          // ban tra don
        if (parriedSrc != null)
        {
            var boss = parriedSrc.GetComponentInParent<BossController>();
            if (boss != null)
            {
                boss.TakeDamage(counterDamage, transform);
                Fx.Spark(boss.transform.position + Vector3.up * 1.5f);
                Fx.Shake(0.25f, 0.18f);
            }
        }
        yield return new WaitForSeconds(0.1f);
        ShowFrame(counterFrames, 5);
        yield return new WaitForSeconds(0.2f);
        state = State.Normal;
    }

    // ---------- Nhan sat thuong (tra ve true neu bi trung that) ----------
    public bool TakeHit(int dmg, Transform src)
    {
        if (dead || state == State.Dash || Time.time < invulUntil) return false;

        float srcDx = src != null ? (src.position.x - transform.position.x) : 0f;
        bool inFront = src == null || Mathf.Abs(srcDx) < 0.25f || Mathf.Sign(srcDx) == facing;
        if (state == State.Counter && counterOpen && inFront)
        {
            parried = true; parriedSrc = src;
            invulUntil = Time.time + 0.7f;
            var boss = src != null ? src.GetComponentInParent<BossController>() : null;
            if (boss != null) boss.GetParried(transform);     // boss bi choang
            return false;
        }

        invulUntil = Time.time + hitInvulTime;
        hurtTimer = 0.25f;
        health = Mathf.Max(0, health - dmg);
        float dir = src != null ? Mathf.Sign(transform.position.x - src.position.x) : -facing;
        if (Mathf.Abs(srcDx) < 0.01f) dir = -facing;
        rb.linearVelocity = new Vector2(dir * 6f, 5f);
        if (health <= 0)
        {
            dead = true;
            hurtTimer = 0f;
            currentAnim = null;
            counterOpen = false;
            parried = false;
            StopAllCoroutines();
            EndPassThroughImmediate();
            rb.gravityScale = baseGravity;
            rb.linearVelocity = Vector2.zero;
        }
        return true;
    }

    // ---------- Animation ----------
    void UpdateAnimation(bool grounded)
    {
        if (state == State.Counter) return;                   // do coroutine tu ve
        float safeActionFps = Mathf.Max(0.1f, actionFps);
        float safeRunFps = Mathf.Max(0.1f, runFps);
        float safeIdleFps = Mathf.Max(0.1f, idleFps);
        if (state == State.Dash) { Animate(dashFrames, safeActionFps, false); return; }
        if (state == State.Attack) { Animate(attackFrames, safeActionFps, false); return; }
        if (hurtTimer > 0f && hurtFrames != null && hurtFrames.Length > 0)
        {
            Animate(hurtFrames, safeActionFps, false);
            return;
        }

        if (!grounded)
        {
            if (jumpFrames == null || jumpFrames.Length < 5) return;
            float vy = rb.linearVelocity.y;
            int idx;
            if (vy > 4.5f) idx = 1;
            else if (vy > 1.2f) idx = 2;
            else if (vy >= -1.2f) idx = 3;
            else idx = 4;
            if (jumpFrames[idx] != null) sr.sprite = jumpFrames[idx];
            currentAnim = null;
        }
        else if (landTimer > 0f && jumpFrames != null && jumpFrames.Length >= 6 && Mathf.Abs(rb.linearVelocity.x) < 0.5f)
        {
            if (jumpFrames[5] != null) sr.sprite = jumpFrames[5];
            currentAnim = null;
        }
        else if (Mathf.Abs(rb.linearVelocity.x) > 0.1f) Animate(runFrames, safeRunFps, true);
        else if (idleFrames != null && idleFrames.Length > 0) Animate(idleFrames, safeIdleFps, true);
        else if (runFrames != null && runFrames.Length > 0 && runFrames[0] != null) { sr.sprite = runFrames[0]; currentAnim = null; }
    }

    void Animate(Sprite[] frames, float fps, bool loop)
    {
        if (frames == null || frames.Length == 0 || fps <= 0f || sr == null) return;
        if (frames != currentAnim) { currentAnim = frames; animTime = 0f; }
        animTime += Time.deltaTime;
        int i = (int)(animTime * fps);
        i = loop ? i % frames.Length : Mathf.Min(i, frames.Length - 1);
        if (frames[i] != null) sr.sprite = frames[i];
    }

    void SpawnGhost()
    {
        if (sr == null || sr.sprite == null) return;
        var g = new GameObject("Ghost");
        g.transform.position = transform.position;
        g.transform.localScale = transform.localScale;
        var gs = g.AddComponent<SpriteRenderer>();
        gs.sprite = sr.sprite;
        gs.sortingLayerID = sr.sortingLayerID;
        gs.sortingOrder = sr.sortingOrder - 1;
        gs.color = new Color(0.5f, 0.85f, 1f, 0.45f);
        Destroy(g, 0.15f);
    }

    // ---------- Ban cung ----------
    float Ppu() => (attackFrames != null && attackFrames.Length > 0 && attackFrames[0] != null) ? attackFrames[0].pixelsPerUnit : 32f;

    void Shoot()
    {
        float ppu = Ppu();
        Vector3 pos = transform.position + new Vector3(firePixelOffset.x * facing, firePixelOffset.y, 0f) / ppu;

        var go = new GameObject("Arrow");
        go.transform.position = pos;
        go.transform.localScale = new Vector3(facing, 1f, 1f);

        var s = go.AddComponent<SpriteRenderer>();
        s.sprite = GetArrowSprite(ppu);
        s.sortingOrder = sr.sortingOrder + 1;

        var arb = go.AddComponent<Rigidbody2D>();
        arb.gravityScale = 0f;
        arb.linearVelocity = new Vector2(arrowSpeed * facing, 0f);

        var bc = go.AddComponent<BoxCollider2D>();
        bc.isTrigger = true; bc.size = new Vector2(1f, 0.2f);

        var arrow = go.AddComponent<Arrow>();   // them SAU Rigidbody2D
        arrow.damage = 50;

        Destroy(go, 3f);
    }

    Sprite GetArrowSprite(float ppu)
    {
        if (arrowSprite != null) return arrowSprite;
        var tex = new Texture2D(16, 3) { filterMode = FilterMode.Point };
        var clear = new Color(0, 0, 0, 0);
        for (int x = 0; x < 16; x++) for (int y = 0; y < 3; y++) tex.SetPixel(x, y, clear);
        for (int x = 0; x < 13; x++) tex.SetPixel(x, 1, new Color(0.55f, 0.35f, 0.18f));
        var steel = new Color(0.85f, 0.9f, 0.95f);
        for (int x = 13; x < 16; x++) tex.SetPixel(x, 1, steel);
        tex.SetPixel(13, 0, steel); tex.SetPixel(13, 2, steel);
        for (int x = 0; x < 2; x++) { tex.SetPixel(x, 0, Color.red); tex.SetPixel(x, 2, Color.red); }
        tex.Apply();
        arrowSprite = Sprite.Create(tex, new Rect(0, 0, 16, 3), new Vector2(0.5f, 0.5f), ppu);
        return arrowSprite;
    }

    bool IsGrounded()
    {
        if (col == null) return false;
        int n = col.GetContacts(contacts);
        for (int i = 0; i < n; i++) if (contacts[i].normal.y > 0.5f) return true;
        return false;
    }

    // ---------- UI: mau + hoi chieu (goc duoi trai, khong de len thanh mau boss) ----------
    void DrawBar(Rect r, float frac, Color fill)
    {
        GUI.color = Color.black; GUI.DrawTexture(r, Texture2D.whiteTexture);
        GUI.color = fill; GUI.DrawTexture(new Rect(r.x + 2, r.y + 2, (r.width - 4) * Mathf.Clamp01(frac), r.height - 4), Texture2D.whiteTexture);
        GUI.color = Color.white;
    }

    void OnGUI()
    {
        if (smallStyle == null) smallStyle = new GUIStyle(GUI.skin.label) { fontSize = 11 };
        float w = 260f, y = Screen.height - 64f;
        int safeMaxHp = Mathf.Max(1, maxHealth);
        float f = Mathf.Clamp01((float)health / safeMaxHp);
        GUI.Label(new Rect(20, y - 22, w, 20), "HP " + Mathf.Max(0, health) + "/" + safeMaxHp);
        DrawBar(new Rect(20, y, w, 20), f, Color.Lerp(new Color(.9f, .15f, .15f), new Color(.2f, .85f, .3f), f));

        float dashFrac = 1f - Mathf.Clamp01(dashCd / Mathf.Max(0.01f, dashCooldown));
        float cFrac = 1f - Mathf.Clamp01(counterCdT / Mathf.Max(0.01f, counterCooldown));
        GUI.Label(new Rect(20, y + 22, 125, 16), "DASH (Shift)", smallStyle);
        DrawBar(new Rect(20, y + 38, 125, 10), dashFrac, new Color(.4f, .8f, 1f));
        GUI.Label(new Rect(155, y + 22, 125, 16), "COUNTER (K)", smallStyle);
        DrawBar(new Rect(155, y + 38, 125, 10), cFrac, new Color(1f, .85f, .3f));

        if (dead) GUI.Label(new Rect(Screen.width / 2f - 130, Screen.height / 2f - 20, 320, 40), "BAN DA CHET - nhan R de choi lai");
    }
}
