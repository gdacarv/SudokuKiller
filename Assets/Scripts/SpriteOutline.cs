using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Tilemaps;

public class SpriteOutline : MonoBehaviour
{
    public enum Mode { FourDirections, EightDirections }

    [Header("Appearance")]
    public Color outlineColor = Color.white;
    [Min(1)] public int outlinePixels = 2;
    public Mode outlineMode = Mode.EightDirections;

    [Header("Behaviour")]
    public DragInputProvider inputProvider;
    public bool suppressWhileDragging = true;

    /// Set to true by external systems (e.g. controller selection) to force the outline visible.
    /// Has no effect when the object is not interactive.
    public bool IsSelected { get; set; }

    /// True while the pointer is over this object and it is the topmost hovered one.
    public bool IsHovered { get; private set; }

    /// Set by external systems (e.g. HoverTagFlash) to force the outline visible without touching IsSelected.
    public bool IsFlashing { get; set; }

    /// When set while IsFlashing, replaces outlineColor.
    public Color? FlashColorOverride { get; set; }

    /// False when there is no Collider2D on this object or its children. Then only IsFlashing can show the outline.
    public bool IsInteractive => _colliders != null && _colliders.Length > 0;

    Color CurrentColor => IsFlashing && FlashColorOverride.HasValue ? FlashColorOverride.Value : outlineColor;

    static readonly Vector2[] Dirs4 =
    {
        Vector2.up, Vector2.down, Vector2.left, Vector2.right
    };

    static readonly Vector2[] Dirs8 =
    {
        Vector2.up, Vector2.down, Vector2.left, Vector2.right,
        new Vector2( 1,  1), new Vector2( 1, -1),
        new Vector2(-1,  1), new Vector2(-1, -1)
    };

    // Sprite path
    SpriteRenderer[] _spriteSrcs;
    SpriteRenderer[][] _spriteOutlines;

    // Tilemap path
    Tilemap _tilemap;
    TilemapRenderer _tilemapSrc;
    GameObject[] _tilemapOutlineGOs;
    Tilemap[] _tilemapOutlineTMs;
    TilemapRenderer[] _tilemapOutlineTRs;
    float _pixelsPerUnit;

    Collider2D[] _colliders;

    bool _active;

    static readonly List<SpriteOutline> _instances = new();

    static Material _silhouetteMat;

    static Material GetSilhouetteMaterial()
    {
        if (_silhouetteMat != null) return _silhouetteMat;
        var shader = Shader.Find("Custom/SpriteSilhouette");
        if (shader == null) return null;
        _silhouetteMat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
        return _silhouetteMat;
    }

#if UNITY_EDITOR
    void OnValidate()
    {
        if (inputProvider == null)
            inputProvider = FindFirstObjectByType<DragInputProvider>();
    }
#endif

    void Awake()
    {
        _colliders = GetComponentsInChildren<Collider2D>(true);
        if (inputProvider == null)
            inputProvider = FindFirstObjectByType<DragInputProvider>();

        // Scan for SpriteRenderers BEFORE building outlines (so outlines aren't picked up).
        // Only include enabled renderers so disabled decoration children (e.g. BlockedGridCell)
        // don't prevent falling through to the tilemap outline path.
        var all = GetComponentsInChildren<SpriteRenderer>(includeInactive: true);
        var list = new List<SpriteRenderer>(all.Length);
        foreach (var sr in all)
        {
            if (!sr.gameObject.activeInHierarchy || !sr.enabled) continue;
            // Markers hide their own renderer in Awake, which may run after ours.
            var marker = sr.GetComponent<GridEntityMarker>();
            if (marker != null && marker.hideAtRuntime) continue;
            list.Add(sr);
        }
        _spriteSrcs = list.ToArray();

        _tilemap = GetComponent<Tilemap>();
        _tilemapSrc = GetComponent<TilemapRenderer>();

        if (_spriteSrcs.Length > 0)
            BuildSpriteOutlines();
        else if (_tilemap != null && _tilemapSrc != null)
            BuildTilemapOutlines();
        else
        {
            Debug.LogWarning($"[SpriteOutline] {name}: requires SpriteRenderer (root or child) or Tilemap+TilemapRenderer.", this);
            enabled = false;
        }
    }

    void BuildSpriteOutlines()
    {
        var dirs = outlineMode == Mode.FourDirections ? Dirs4 : Dirs8;
        var mat = GetSilhouetteMaterial();

        _spriteOutlines = new SpriteRenderer[_spriteSrcs.Length][];
        for (int s = 0; s < _spriteSrcs.Length; s++)
        {
            _spriteOutlines[s] = new SpriteRenderer[dirs.Length];
            for (int i = 0; i < dirs.Length; i++)
            {
                var go = new GameObject("_Outline" + i);
                go.hideFlags = HideFlags.HideAndDontSave;
                go.transform.SetParent(_spriteSrcs[s].transform, worldPositionStays: false);
                var sr = go.AddComponent<SpriteRenderer>();
                if (mat != null) sr.material = mat;
                sr.enabled = false;
                _spriteOutlines[s][i] = sr;
            }
        }
    }

    void BuildTilemapOutlines()
    {
        _pixelsPerUnit = ResolveTilemapPPU();
        var dirs = outlineMode == Mode.FourDirections ? Dirs4 : Dirs8;
        var mat = GetSilhouetteMaterial();

        _tilemapOutlineGOs = new GameObject[dirs.Length];
        _tilemapOutlineTMs = new Tilemap[dirs.Length];
        _tilemapOutlineTRs = new TilemapRenderer[dirs.Length];

        for (int i = 0; i < dirs.Length; i++)
        {
            var go = new GameObject("_Outline" + i);
            go.hideFlags = HideFlags.HideAndDontSave;
            go.transform.SetParent(transform, worldPositionStays: false);

            var tm = go.AddComponent<Tilemap>();
            var tr = go.AddComponent<TilemapRenderer>();
            if (mat != null) tr.material = mat;
            tr.sortingLayerID = _tilemapSrc.sortingLayerID;
            tr.sortingOrder = _tilemapSrc.sortingOrder - 1;
            tr.enabled = false;

            CopyTilesToChild(tm);

            _tilemapOutlineGOs[i] = go;
            _tilemapOutlineTMs[i] = tm;
            _tilemapOutlineTRs[i] = tr;
        }
    }

    void CopyTilesToChild(Tilemap dest)
    {
        dest.tileAnchor = _tilemap.tileAnchor;
        var bounds = _tilemap.cellBounds;
        dest.SetTilesBlock(bounds, _tilemap.GetTilesBlock(bounds));

        // Force white vertex color per cell so outlineColor from the shader is unmodified.
        foreach (var pos in bounds.allPositionsWithin)
        {
            if (_tilemap.GetTile(pos) != null)
                dest.SetColor(pos, Color.white);
        }
    }

    float ResolveTilemapPPU()
    {
        foreach (var pos in _tilemap.cellBounds.allPositionsWithin)
        {
            var sprite = _tilemap.GetSprite(pos);
            if (sprite != null)
                return sprite.pixelsPerUnit;
        }
        return 100f;
    }

    /// Call after modifying source Tilemap tiles at runtime to re-sync outline children.
    public void RefreshTiles()
    {
        if (_tilemapOutlineTMs == null) return;
        _pixelsPerUnit = ResolveTilemapPPU();
        foreach (var tm in _tilemapOutlineTMs)
            CopyTilesToChild(tm);
    }

    void OnEnable()
    {
        _instances.Add(this);
    }

    void OnDisable()
    {
        _instances.Remove(this);
    }

    void Update()
    {
        bool hovered = false;
        if (IsInteractive && inputProvider != null && !(suppressWhileDragging && inputProvider.IsHeld))
        {
            Vector3 pointerWorldPos = inputProvider.PointerWorldPosition;
            if (AnyColliderOverlaps(pointerWorldPos))
                hovered = IsTopmostHovered(pointerWorldPos);
        }
        IsHovered = hovered;
        _active = IsFlashing || (IsInteractive && (hovered || IsSelected));
    }

    bool AnyColliderOverlaps(Vector2 worldPoint)
    {
        for (int i = 0; i < _colliders.Length; i++)
            if (_colliders[i].OverlapPoint(worldPoint)) return true;
        return false;
    }

    bool IsTopmostHovered(Vector3 pointerWorldPos)
    {
        SpriteOutline topmost = null;
        int topmostLayerValue = int.MinValue;
        int topmostOrder = int.MinValue;
        int topmostID = int.MinValue;

        foreach (var instance in _instances)
        {
            if (!instance.AnyColliderOverlaps(pointerWorldPos)) continue;

            instance.GetSortingKey(pointerWorldPos, out int layerValue, out int order);
            int id = instance.GetInstanceID();

            if (layerValue > topmostLayerValue ||
                (layerValue == topmostLayerValue && order > topmostOrder) ||
                (layerValue == topmostLayerValue && order == topmostOrder && id > topmostID))
            {
                topmost = instance;
                topmostLayerValue = layerValue;
                topmostOrder = order;
                topmostID = id;
            }
        }

        return topmost == this;
    }

    // Multi-part objects have sprites with different sort orders; rank by the topmost one under the
    // pointer, falling back to all sprites if none's bounds contain it.
    void GetSortingKey(Vector2 worldPoint, out int layerValue, out int order)
    {
        if (_spriteSrcs != null && _spriteSrcs.Length > 0)
        {
            layerValue = int.MinValue;
            order = int.MinValue;
            bool anyUnderPointer = false;
            foreach (var sr in _spriteSrcs)
                if (sr.bounds.Contains(new Vector3(worldPoint.x, worldPoint.y, sr.bounds.center.z)))
                {
                    anyUnderPointer = true;
                    break;
                }

            foreach (var sr in _spriteSrcs)
            {
                if (anyUnderPointer &&
                    !sr.bounds.Contains(new Vector3(worldPoint.x, worldPoint.y, sr.bounds.center.z)))
                    continue;
                int lv = SortingLayer.GetLayerValueFromID(sr.sortingLayerID);
                if (lv > layerValue || (lv == layerValue && sr.sortingOrder > order))
                {
                    layerValue = lv;
                    order = sr.sortingOrder;
                }
            }
        }
        else if (_tilemapSrc != null)
        {
            layerValue = SortingLayer.GetLayerValueFromID(_tilemapSrc.sortingLayerID);
            order = _tilemapSrc.sortingOrder;
        }
        else
        {
            layerValue = int.MinValue;
            order = int.MinValue;
        }
    }

    void LateUpdate()
    {
        if (_spriteOutlines != null)
            LateUpdateSprite();
        else if (_tilemapOutlineTRs != null)
            LateUpdateTilemap();
    }

void LateUpdateSprite()
    {
        var dirs = outlineMode == Mode.FourDirections ? Dirs4 : Dirs8;

        int minLayerValue = int.MaxValue;
        int minOrder = int.MaxValue;
        int minLayerID = _spriteSrcs[0].sortingLayerID;
        foreach (var sr in _spriteSrcs)
        {
            // Skip disabled or inactive renderers — they don't contribute to the outline.
            if (!sr.enabled || !sr.gameObject.activeInHierarchy) continue;
            int lv = SortingLayer.GetLayerValueFromID(sr.sortingLayerID);
            if (lv < minLayerValue || (lv == minLayerValue && sr.sortingOrder < minOrder))
            {
                minLayerValue = lv;
                minOrder = sr.sortingOrder;
                minLayerID = sr.sortingLayerID;
            }
        }

        for (int s = 0; s < _spriteSrcs.Length; s++)
        {
            var src = _spriteSrcs[s];
            var outlines = _spriteOutlines[s];

            if (!src.enabled || !src.gameObject.activeInHierarchy || src.sprite == null)
            {
                foreach (var o in outlines) o.enabled = false;
                continue;
            }

            float step = outlinePixels / src.sprite.pixelsPerUnit;

            for (int i = 0; i < outlines.Length; i++)
            {
                var o = outlines[i];
                o.enabled = _active;
                o.sprite = src.sprite;
                o.flipX = src.flipX;
                o.flipY = src.flipY;
                o.sortingLayerID = minLayerID;
                o.sortingOrder = minOrder - 1;
                o.color = CurrentColor;
                o.transform.localPosition = (Vector3)(dirs[i] * step);
                o.transform.localRotation = Quaternion.identity;
                o.transform.localScale = Vector3.one;
            }
        }
    }

    void LateUpdateTilemap()
    {
        float step = outlinePixels / _pixelsPerUnit;
        var dirs = outlineMode == Mode.FourDirections ? Dirs4 : Dirs8;

        for (int i = 0; i < _tilemapOutlineTRs.Length; i++)
        {
            var tr = _tilemapOutlineTRs[i];
            tr.enabled = _active;
            tr.sortingLayerID = _tilemapSrc.sortingLayerID;
            tr.sortingOrder = _tilemapSrc.sortingOrder - 1;
            _tilemapOutlineTMs[i].color = CurrentColor;
            _tilemapOutlineGOs[i].transform.localPosition = (Vector3)(dirs[i] * step);
            _tilemapOutlineGOs[i].transform.localRotation = Quaternion.identity;
            _tilemapOutlineGOs[i].transform.localScale = Vector3.one;
        }
    }

    void OnDestroy()
    {
        if (_spriteOutlines != null)
            foreach (var outlines in _spriteOutlines)
                foreach (var o in outlines)
                    if (o != null) Destroy(o.gameObject);

        if (_tilemapOutlineGOs != null)
            foreach (var go in _tilemapOutlineGOs)
                if (go != null) Destroy(go);
    }
}
