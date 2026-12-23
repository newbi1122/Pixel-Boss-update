using UnityEngine;
using UnityEngine.SceneManagement;

/// Tao 2 buc tuong vo hinh co dinh o mep trai va mep phai khung hinh (dong thoi gioi han theo mat dat),
/// giup nguoi choi va boss khong the di chuyen hoac roi ra ngoai man hinh.
/// Tu dong hoat dong khi vao scene ma khong can keo tha thu cong.
public class ArenaBounds : MonoBehaviour
{
    [Header("Cau hinh tuong 2 ben")]
    [SerializeField] private float wallThickness = 2f;
    [SerializeField] private float wallHeight = 40f;
    [SerializeField] private float edgeInset = 0.05f;        // lui nhe vao trong de nhan vat luon nam gon trong khung hinh
    [SerializeField] private bool clampToGround = true;      // khong cho vuot qua mep mat dat neu man hinh qua rong

    Camera cam;
    Transform leftWall, rightWall;
    PhysicsMaterial2D wallMat;
    float baseCamX, baseCamY;
    float lastAspect = -1f, lastOrtho = -1f;
    bool hasCamOrigin, hasGroundBounds;
    float groundMinX, groundMaxX;

    static bool sceneHooked;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatic() { sceneHooked = false; }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void AutoCreate()
    {
        if (!sceneHooked)
        {
            SceneManager.sceneLoaded += OnSceneLoaded;
            sceneHooked = true;
        }
        EnsureExists();
    }

    static void OnSceneLoaded(Scene s, LoadSceneMode m) { EnsureExists(); }

    static void EnsureExists()
    {
        if (FindAnyObjectByType<ArenaBounds>() != null) return;
        if (FindAnyObjectByType<playercontroller>() == null && FindAnyObjectByType<BossController>() == null) return;
        new GameObject("ArenaBounds").AddComponent<ArenaBounds>();
    }

    void Awake()
    {
        wallThickness = Mathf.Max(0.5f, wallThickness);
        wallHeight = Mathf.Max(5f, wallHeight);

        // Vat lieu khong ma sat de nhan vat khong bi dinh vao tuong khi nhay sat mep
        wallMat = new PhysicsMaterial2D("ArenaWallNoFriction") { friction = 0f, bounciness = 0f };
        leftWall = CreateWall("WallLeft");
        rightWall = CreateWall("WallRight");

        CacheGroundBounds();
        UpdateWalls(true);
    }

    Transform CreateWall(string wallName)
    {
        var go = new GameObject(wallName);
        go.transform.SetParent(transform, false);
        var bc = go.AddComponent<BoxCollider2D>();
        bc.size = new Vector2(wallThickness, wallHeight);
        bc.isTrigger = false;
        bc.sharedMaterial = wallMat;
        return go.transform;
    }

    void CacheGroundBounds()
    {
        hasGroundBounds = false;
        if (!clampToGround) return;

        float bestWidth = 0f;
        foreach (var c in FindObjectsByType<Collider2D>())
        {
            if (c == null || c.isTrigger || !c.enabled) continue;
            if (c.transform.IsChildOf(transform)) continue;
            if (c.GetComponentInParent<playercontroller>() != null) continue;
            if (c.GetComponentInParent<BossController>() != null) continue;
            if (c.GetComponentInParent<Arrow>() != null) continue;
            if (c.GetComponentInParent<BossWave>() != null) continue;

            Bounds b = c.bounds;
            if (b.size.x > bestWidth && b.size.x >= 4f)
            {
                bestWidth = b.size.x;
                groundMinX = b.min.x;
                groundMaxX = b.max.x;
                hasGroundBounds = true;
            }
        }
    }

    void LateUpdate()
    {
        UpdateWalls(false);
    }

    void UpdateWalls(bool force)
    {
        if (cam == null) cam = Camera.main;
        if (cam == null || !cam.orthographic) return;

        if (!hasCamOrigin)
        {
            baseCamX = cam.transform.position.x;
            baseCamY = cam.transform.position.y;
            hasCamOrigin = true;
        }

        float ortho = cam.orthographicSize;
        float aspect = cam.aspect;

        if (!force &&
            Mathf.Approximately(ortho, lastOrtho) &&
            Mathf.Approximately(aspect, lastAspect))
            return;

        lastOrtho = ortho;
        lastAspect = aspect;

        float halfW = Mathf.Max(1f, ortho * Mathf.Max(0.1f, aspect));
        float minX = baseCamX - halfW;
        float maxX = baseCamX + halfW;

        if (clampToGround && hasGroundBounds)
        {
            minX = Mathf.Max(minX, groundMinX);
            maxX = Mathf.Min(maxX, groundMaxX);
        }

        if (maxX - minX < 2f)
        {
            float mid = (minX + maxX) * 0.5f;
            minX = mid - 1f;
            maxX = mid + 1f;
        }

        float halfThick = wallThickness * 0.5f;
        leftWall.position = new Vector3(minX - halfThick + edgeInset, baseCamY, 0f);
        rightWall.position = new Vector3(maxX + halfThick - edgeInset, baseCamY, 0f);
    }

    void OnDestroy()
    {
        if (wallMat != null) Destroy(wallMat);
    }
}
