using UnityEngine;

/// Song kiem cua boss (bay ngang). Nguoi choi dash = ne, phan don (K) = boss bi choang.
public class BossWave : MonoBehaviour
{
    int damage; Transform owner; BossController boss;
    bool hit;
    static Sprite sprite;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { sprite = null; }

    public static BossWave Spawn(Transform owner, Vector3 pos, int dir, float speed, int dmg, BossController boss)
    {
        int d = dir >= 0 ? 1 : -1;
        var go = new GameObject("BossWave");
        go.transform.position = pos;
        go.transform.localScale = new Vector3(d, 1f, 1f);

        var sr = go.AddComponent<SpriteRenderer>();
        sr.sprite = GetSprite(); sr.sortingOrder = 40;

        var rb = go.AddComponent<Rigidbody2D>();             // them Rigidbody TRUOC khi them BossWave
        rb.gravityScale = 0f;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.linearVelocity = new Vector2(d * speed, 0f);

        var bc = go.AddComponent<BoxCollider2D>();
        bc.isTrigger = true; bc.size = new Vector2(0.8f, 1.8f);

        var w = go.AddComponent<BossWave>();
        w.damage = dmg; w.owner = owner; w.boss = boss;
        Destroy(go, 2f);
        return w;
    }

    void OnTriggerEnter2D(Collider2D other)
    {
        if (hit) return;
        if (other.GetComponentInParent<BossController>() != null) return;
        var p = other.GetComponentInParent<playercontroller>();
        if (p != null)
        {
            hit = true;
            bool landed = p.TakeHit(damage, owner);          // false neu dash (bat tu) hoac phan don thanh cong
            if (boss != null) boss.OnWaveHit(landed);
            Fx.Burst(transform.position, new Color(1f, .3f, .35f), 8, 4f, .3f);
            Destroy(gameObject);
        }
        else if (!other.isTrigger && other.GetComponentInParent<Arrow>() == null)
        {
            hit = true;
            Destroy(gameObject);                             // trung dat/tuong
        }
    }

    static Sprite GetSprite()
    {
        if (sprite != null && sprite.texture != null) return sprite;
        int w = 20, h = 28;
        var t = new Texture2D(w, h) { filterMode = FilterMode.Point };
        for (int x = 0; x < w; x++) for (int y = 0; y < h; y++)
        {
            float dx = x - 4f, dy = y - h / 2f; float d = Mathf.Sqrt(dx * dx + dy * dy);
            bool band = x >= 4 && d >= 10f && d <= 14f;
            t.SetPixel(x, y, !band ? Color.clear : (d > 12f ? new Color(1f, .25f, .3f) : Color.white));
        }
        t.Apply();
        sprite = Sprite.Create(t, new Rect(0, 0, w, h), new Vector2(.5f, .5f), 16f);
        return sprite;
    }
}
