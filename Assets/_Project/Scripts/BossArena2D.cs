using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

[DisallowMultipleComponent]
[DefaultExecutionOrder(-5)]
[RequireComponent(typeof(BoxCollider2D))]
public sealed class BossArena2D : MonoBehaviour
{
    [System.Serializable]
    private sealed class Platform
    {
        public BoxCollider2D surface;
        public GameObject wideTiles;
        public GameObject narrowTiles;
        public SpriteRenderer narrowLeftCap;
        public SpriteRenderer narrowRightCap;
        [Min(1f)] public float narrowWidth = 1f;
        public Vector2 lowStand;
        [System.NonSerialized] public float raisedX;
    }

    [SerializeField] private BossFightController fight;
    [SerializeField] private PlayerController2D player;
    [SerializeField] private BoxCollider2D entryBoundary;
    [SerializeField] private Platform[] platforms;
    [SerializeField] private GameObject raisedSpikes;
    [SerializeField] private GameObject lowSpikes;
    [SerializeField] private GameObject bats;
    [SerializeField] private Bounds cameraFraming;
    [SerializeField] private float floorY = 1.01f;
    [SerializeField] private float raisedSurface = 3.25f;
    [SerializeField, Min(0f)] private float batRespawnDelay = 3f;

    private sealed class ArenaBat
    {
        public EnemyInteraction2D enemy;
        public Rigidbody2D body;
        public BoxCollider2D collider;
        public Vector2 spawn;
        public float respawnAt;
    }

    private PlayerHealth2D health;
    private Rigidbody2D playerBody;
    private CapsuleCollider2D playerCollider;
    private Collider2D pitSpikes;
    private ArenaBat[] arenaBats;
    private readonly List<Sprite> croppedPlatformCaps = new List<Sprite>(2);
    private int lastSafePlatform;

    internal Bounds CameraFraming => cameraFraming;
    internal float FloorY => floorY;
    internal float RaisedSurface => raisedSurface;

    private void Awake()
    {
        foreach (var platform in platforms)
        {
            platform.raisedX = platform.surface.transform.position.x;
            if (platform.narrowLeftCap != null && platform.narrowRightCap != null)
            {
                var capWidth = platform.narrowWidth * 0.5f;
                CropPlatformCap(platform.narrowLeftCap, capWidth, left: true);
                CropPlatformCap(platform.narrowRightCap, capWidth, left: false);
            }
        }

        health = player.GetComponent<PlayerHealth2D>();
        playerBody = player.GetComponent<Rigidbody2D>();
        playerCollider = player.GetComponent<CapsuleCollider2D>();
        pitSpikes = lowSpikes.GetComponent<Collider2D>();
        var enemies = bats.GetComponentsInChildren<EnemyInteraction2D>(true);
        arenaBats = new ArenaBat[enemies.Length];
        for (var i = 0; i < enemies.Length; i++)
        {
            var bat = new ArenaBat
            {
                enemy = enemies[i],
                body = enemies[i].GetComponent<Rigidbody2D>(),
                collider = enemies[i].GetComponent<BoxCollider2D>(),
                spawn = enemies[i].transform.position
            };
            arenaBats[i] = bat;
            bat.enemy.Defeated += OnBatDefeated;
        }
    }

    private void OnDestroy()
    {
        foreach (var cap in croppedPlatformCaps)
            Destroy(cap);

        if (arenaBats == null)
            return;

        foreach (var bat in arenaBats)
            if (bat.enemy != null)
                bat.enemy.Defeated -= OnBatDefeated;
    }

    private void FixedUpdate()
    {
        if (fight.State != BossFightController.FightState.Phase3Vulnerable || health.CurrentHealth == 0)
            return;

        var foot = player.FootPosition;
        if (player.IsGrounded)
        {
            for (var i = 0; i < platforms.Length; i++)
            {
                var top = platforms[i].surface.bounds;
                if (Mathf.Abs(foot.y - top.max.y) <= 0.075f
                    && foot.x >= top.min.x && foot.x <= top.max.x)
                    lastSafePlatform = i;
            }
        }

        // A missed bounce costs the usual spike damage and returns to the last safe stand.
        // The pit floor cannot become an alternative takeoff point.
        if ((pitSpikes.IsTouching(playerCollider) || foot.y < floorY + 0.08f)
            && health.TryTakeSpikeDamage(1, Vector2.zero))
        {
            if (health.CurrentHealth == 0)
                return;

            var stand = LowStand(lastSafePlatform);
            // On the final platform, leave space beside the boss for the last jump.
            if (lastSafePlatform == platforms.Length - 1)
                stand.x -= 0.36f;
            stand.y += playerBody.position.y - foot.y + 0.015f;
            player.RecoverFromBossPit(stand);
        }

        foreach (var bat in arenaBats)
        {
            if (!bat.enemy.IsDefeated || Time.fixedTime < bat.respawnAt)
                continue;

            var spawnBounds = new Bounds(bat.spawn + bat.collider.offset, bat.collider.size);
            spawnBounds.Expand(0.12f);
            if (spawnBounds.Intersects(playerCollider.bounds))
                continue;

            bat.body.position = bat.spawn;
            bat.enemy.RestoreArenaBat();
        }
    }

    private void OnBatDefeated(EnemyInteraction2D enemy, PlayerHealth2D attacker)
    {
        foreach (var bat in arenaBats)
            if (bat.enemy == enemy)
                bat.respawnAt = Time.fixedTime + batRespawnDelay;
    }

    private void OnTriggerEnter2D(Collider2D other) => TryEnter(other);
    private void OnTriggerStay2D(Collider2D other) => TryEnter(other);

    private void TryEnter(Collider2D other)
    {
        if (other.attachedRigidbody != null && fight.TryStart(other.attachedRigidbody))
        {
            entryBoundary.enabled = true;
            GetComponent<BoxCollider2D>().enabled = false;
        }
    }

    internal float PlatformX(int index) => platforms[index].surface.transform.position.x;
    internal Vector2 PlatformPosition(int index) => platforms[index].surface.transform.position;
    internal Vector2 LowStand(int index) => platforms[index].lowStand;

    internal void SetPlatforms(float surfaceY, float drop)
    {
        foreach (var platform in platforms)
        {
            var stand = platform.surface.transform;
            stand.position = Vector2.Lerp(new Vector2(platform.raisedX, surfaceY), platform.lowStand, drop);
            stand.gameObject.SetActive(true);
        }
    }

    private void CropPlatformCap(SpriteRenderer renderer, float width, bool left)
    {
        var original = renderer.sprite;
        var rect = original.rect;
        var pixels = Mathf.Round(width * original.pixelsPerUnit);
        // Trim the inner seam. The outside edge keeps the original pixels and scale.
        if (!left)
            rect.x += rect.width - pixels;
        rect.width = pixels;
        var cropped = Sprite.Create(original.texture, rect, Vector2.one * 0.5f,
            original.pixelsPerUnit, 0, SpriteMeshType.FullRect);
        renderer.sprite = cropped;
        croppedPlatformCaps.Add(cropped);
    }

    internal void EnableRaisedSpikes() => raisedSpikes.SetActive(true);

    internal void DisarmRaisedSpikes() => raisedSpikes.GetComponent<Collider2D>().enabled = false;

    internal void RevealLowHazards()
    {
        foreach (var platform in platforms)
        {
            var size = platform.surface.size;
            size.x = platform.narrowWidth;
            platform.surface.size = size;
            platform.wideTiles.SetActive(false);
            platform.narrowTiles.SetActive(true);
        }
        var source = raisedSpikes.GetComponent<Tilemap>();
        var gaps = lowSpikes.GetComponent<Tilemap>();
        var spike = source.GetTile(source.cellBounds.min);
        gaps.ClearAllTiles();
        for (var i = 0; i < platforms.Length - 1; i++)
        {
            var start = platforms[i].lowStand.x + platforms[i].narrowWidth * 0.5f;
            var end = platforms[i + 1].lowStand.x - platforms[i + 1].narrowWidth * 0.5f;
            for (var x = start; x + 1f <= end; x += 1f)
            {
                var tilePosition = new Vector3(x, floorY, 0f);
                var cell = gaps.WorldToCell(tilePosition);
                var horizontalOffset = x - gaps.CellToWorld(cell).x;
                gaps.SetTile(cell, spike);
                gaps.SetTileFlags(cell, TileFlags.None);
                gaps.SetTransformMatrix(cell, Matrix4x4.Translate(Vector3.right * horizontalOffset));
            }
        }
        lastSafePlatform = 0;
        raisedSpikes.SetActive(false);
        lowSpikes.SetActive(true);
        bats.SetActive(true);
    }

    internal void RetireLowHazards()
    {
        lowSpikes.GetComponent<Collider2D>().enabled = false;
        bats.SetActive(false);
    }
}
