using System.Collections.Generic;
using GameJamKit;
using UnityEngine;

namespace ContextStage
{
    /// <summary>
    /// 스테이지 배경 교체. (에셋 명세 §3 레이어 구조 / §13 StageVisualCatalog)
    ///
    /// - 불투명 Base 배경 → 익명 관객 그룹 → 무대 구조물·조명 순서로 그린다.
    /// - 조명 레이어: Base 위에 자식 SpriteRenderer 로 겹친다 (Order 1)
    /// - 전경 소품: 카메라 화면 좌우 하단 가장자리에 붙인다 (Order 46, 밴드 45 위)
    /// - 장식 관객: 공연장 전용 스프라이트가 있으면 DecorativeCrowd 에 교체 요청
    ///
    /// 스테이지는 StageRuntimeApplied 이벤트 또는 StageRuntimeDirector.CurrentStage 로 알아낸다.
    /// 투어 없이 실행하면 previewStage(있으면)를 쓰고, 그것도 없으면 기존 배경 그대로 둔다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class StageBackgroundView : MonoBehaviour
    {
        internal const int AnonymousCrowdOrder = -1;
        // Base 에서 떼어 낸 장비 레이어. 익명 관객(-1) 앞, 조명(1) 뒤.
        internal const int BackgroundEquipmentOrder = AnonymousCrowdOrder + 1;

        static void PlaceBackdropBehindCrowd(SpriteRenderer backdrop)
        {
            if (backdrop != null)
                backdrop.sortingOrder = Mathf.Min(backdrop.sortingOrder, AnonymousCrowdOrder - 1);
        }

        [Header("기존 배경 (씬의 SpriteRenderer)")]
        [SerializeField, Tooltip("Base 배경. 스프라이트만 교체된다")]
        SpriteRenderer baseRenderer;

        [SerializeField, Tooltip("기존 무대 조명 그림(stage_lights). 스테이지 조명 레이어가 있으면 숨긴다")]
        SpriteRenderer defaultLightRenderer;

        [SerializeField, Tooltip("장식 관객. 공연장 전용 스프라이트가 있을 때만 교체")]
        DecorativeCrowd decorativeCrowd;

        [Header("정렬")]
        [SerializeField] string sortingLayer = "Default";
        [SerializeField, Tooltip("무대 조명의 정렬 순서. 익명 관객 그룹(-1)보다 앞에 그린다.")]
        int lightOverlaySortingOrder = 1;
        [SerializeField, Tooltip("전경 소품 Sorting Order (밴드 45 위)")]
        int foregroundSortingOrder = 46;
        [SerializeField] bool hideDefaultLightsWhenOverlaysExist = true;

        [Header("씬 소품 세트")]
        [SerializeField, Tooltip("Background/[StageSets]. 자식 StageSet 중 stageId 가 맞는 것을 켠다. 세트가 없는 스테이지는 카탈로그로 런타임 생성")]
        Transform stageSetsRoot;

        [Header("미리보기 / 폴백")]
        [SerializeField, Tooltip("투어 없이 Main 을 실행할 때 보여줄 스테이지. 비우면 기존 배경 유지")]
        StageDefinition previewStage;

        readonly List<SpriteRenderer> _spawned = new List<SpriteRenderer>();
        readonly List<Rect> _zoneBuffer = new List<Rect>();
        StageSet _activeSet;

        /// <summary>지금 켜진 씬 소품 세트 (없으면 null). 소품 애니메이션을 걸 때 여기서 Props 를 얻는다.</summary>
        public StageSet ActiveSet => _activeSet;
        Sprite _originalBaseSprite;
        bool _originalBaseEnabled = true;
        bool _originalLightEnabled = true;
        bool _cachedOriginal;
        string _appliedStageId;

        public string AppliedStageId => _appliedStageId;

        VenueMotion _venue;
        void LateUpdate()
        {
            if (GameManager.HasInstance && GameManager.Instance.IsPlaying) _venue?.Tick(Time.deltaTime);
        }

        void OnDestroy() => _venue?.Dispose();

        void Awake()
        {
            // The editor's selected layout can be saved along with the scene.
            // Clear that preview before the tour decides which stage to show.
            if (enabled && stageSetsRoot && stageSetsRoot.GetComponentInChildren<StageSet>())
            {
                ActivateStageSet(null);
                if (baseRenderer) baseRenderer.enabled = true;
                if (defaultLightRenderer) defaultLightRenderer.enabled = true;
            }
            PlaceBackdropBehindCrowd(baseRenderer);
        }
        void OnEnable() => EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
        void OnDisable() => EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);

        void Start()
        {
            if (!string.IsNullOrEmpty(_appliedStageId)) return;

            StageDefinition stage = StageRuntimeDirector.CurrentStage;
            if (stage == null) stage = previewStage;
            if (stage != null) Apply(stage.StageId);
        }

        void OnStageApplied(StageRuntimeApplied e)
        {
            if (e.Stage != null) Apply(e.StageId);
        }

        /// <summary>카탈로그에서 stageId 의 비주얼을 찾아 적용한다. 없으면 false (배경 유지).</summary>
        public bool Apply(string stageId)
        {
            if (!StageVisualCatalog.TryResolve(stageId, out StageVisualEntry entry))
            {
                Debug.LogWarning(
                    $"[StageBackground] '{stageId}' 비주얼 항목이 없습니다. Tools/Tour/Setup Stage Runtime 을 실행하세요.",
                    this);
                return false;
            }

            ApplyEntry(entry);
            _appliedStageId = stageId;
            return true;
        }

        /// <summary>기존 배경(night_city_ground)으로 되돌린다.</summary>
        public void Restore()
        {
            ClearSpawned();
            ActivateStageSet(null);
            if (_cachedOriginal)
            {
                if (baseRenderer != null)
                {
                    baseRenderer.sprite = _originalBaseSprite;
                    baseRenderer.enabled = _originalBaseEnabled;
                }
                if (defaultLightRenderer != null) defaultLightRenderer.enabled = _originalLightEnabled;
            }
            if (decorativeCrowd != null) decorativeCrowd.SetKeepOutZones(null);
            _appliedStageId = null;
        }

        void ApplyEntry(StageVisualEntry entry)
        {
            CacheOriginal();
            ClearSpawned();

            if (baseRenderer != null && entry.backgroundBase != null)
                baseRenderer.sprite = entry.backgroundBase;

            // 씬에 소품 세트가 있으면 그것을 켜고(위치·크기는 씬에서 조절), 없을 때만 카탈로그로 생성한다
            StageSet set = ActivateStageSet(entry.stageId);
            // 보스처럼 두 화면을 잇는 배경은 StageSet의 씬 오브젝트로 배치한다.
            // 다른 스테이지로 돌아오면 공통 Base 렌더러도 반드시 복구한다.
            bool usesSceneBackground = set != null &&
                set.SceneBackground != null && set.SceneBackground.sprite != null;
            if (usesSceneBackground) PlaceBackdropBehindCrowd(set.SceneBackground);
            if (baseRenderer != null)
                baseRenderer.enabled = !usesSceneBackground && _originalBaseEnabled;
            // A hidden or deleted scene layer must stay hidden, even across stage changes.
            var gear = usesSceneBackground ? set.SceneEquipment
                : PlaceBackgroundEquipment(entry.backgroundEquipment, baseRenderer);
            if (set != null)
            {
                if (baseRenderer != null && set.BaseBackgroundOverride != null) baseRenderer.sprite = set.BaseBackgroundOverride;
                if (defaultLightRenderer != null)
                    defaultLightRenderer.enabled = !(hideDefaultLightsWhenOverlaysExist && set.HasLights);
            }
            else
            {
                Transform overlayParent = baseRenderer != null ? baseRenderer.transform : transform;
                int overlayCount = 0;
                if (entry.lightOverlays != null)
                {
                    for (int i = 0; i < entry.lightOverlays.Count; i++)
                    {
                        Sprite sprite = entry.lightOverlays[i];
                        if (sprite == null) continue;

                        SpriteRenderer overlay = SpawnRenderer($"StageLight_{i:00}", overlayParent, sprite,
                            lightOverlaySortingOrder + i);
                        overlay.transform.localPosition = Vector3.zero;
                        overlay.transform.localScale = Vector3.one;
                        overlayCount++;
                    }
                }

                if (defaultLightRenderer != null)
                    defaultLightRenderer.enabled = !(hideDefaultLightsWhenOverlaysExist && overlayCount > 0);

                PlaceForeground(entry.foregroundLeft, "StageForeground_Left", left: true);
                PlaceForeground(entry.foregroundRight, "StageForeground_Right", left: false);
            }

            if (Application.isPlaying)
            {
                if (entry.stageId == "stage_02" && set && !usesSceneBackground)
                    foreach (var candidate in set.GetComponentsInChildren<SpriteRenderer>())
                        if (candidate.sprite && candidate.sprite.name == "stage2_stage_overlay_v2") { gear = candidate; break; }
                _venue = new VenueMotion(entry.stageId, usesSceneBackground ? set.SceneBackground : baseRenderer, gear, set);
            }

            Rect floor = AudienceFloor(entry.stageId, usesSceneBackground ? set.SceneBackground : baseRenderer);
            Rect audienceFloor = Application.isPlaying ? VenueSpeakers.AudienceFloor(set, floor) : floor;
            var roster = FindFirstObjectByType<AudienceRosterPresenter>();
            if (roster != null) roster.SetStageFloor(audienceFloor);
            if (decorativeCrowd != null) decorativeCrowd.SetStageFloor(floor);

            if (decorativeCrowd != null &&
                entry.decorativeCrowdVariants != null &&
                entry.decorativeCrowdVariants.Count > 0)
            {
                decorativeCrowd.ReplaceVariants(entry.decorativeCrowdVariants);
            }

            if (decorativeCrowd != null)
                decorativeCrowd.SetKeepOutZones(ToWorldZones(entry.decorativeCrowdKeepOut,
                    usesSceneBackground ? set.SceneBackground : baseRenderer));
        }

        // Normalized against each painted backdrop (bottom-left origin), independent of zoom and camera shake.
        internal static Rect AudienceFloor(string id, SpriteRenderer backdrop)
        {
            if (!backdrop || !backdrop.sprite) return default;
            Rect uv = id switch
            {
                "stage_01" => Rect.MinMaxRect(.105f, .402f, .895f, .625f), // lamps
                "stage_02" => Rect.MinMaxRect(.091f, .393f, .909f, .593f), // rear wall
                "stage_03" => Rect.MinMaxRect(.104f, .389f, .896f, .577f), // tents and torches
                "stage_04" => Rect.MinMaxRect(.119f, .395f, .881f, .543f), // monitor cabinets
                "stage_05_boss" => Rect.MinMaxRect(.098f, .266f, .902f, .401f), // double-height background
                _ => default
            };
            if (uv.width <= 0) return default;
            Bounds b = backdrop.bounds;
            return Rect.MinMaxRect(b.min.x + uv.xMin * b.size.x, b.min.y + uv.yMin * b.size.y,
                                    b.min.x + uv.xMax * b.size.x, b.min.y + uv.yMax * b.size.y);
        }

        /// <summary>Base 그림의 픽셀 사각형(왼쪽 위 원점)을 그 배경 렌더러 기준 월드 사각형으로 바꾼다.</summary>
        List<Rect> ToWorldZones(List<Rect> pixelRects, SpriteRenderer backdrop)
        {
            _zoneBuffer.Clear();
            if (pixelRects == null || backdrop == null || backdrop.sprite == null) return _zoneBuffer;

            Sprite sprite = backdrop.sprite;
            float ppu = sprite.pixelsPerUnit;
            Vector2 pivot = sprite.pivot;
            float height = sprite.rect.height;
            Transform t = backdrop.transform;
            for (int i = 0; i < pixelRects.Count; i++)
            {
                Rect px = pixelRects[i];
                Vector3 a = t.TransformPoint(new Vector3((px.xMin - pivot.x) / ppu, (height - px.yMax - pivot.y) / ppu, 0f));
                Vector3 b = t.TransformPoint(new Vector3((px.xMax - pivot.x) / ppu, (height - px.yMin - pivot.y) / ppu, 0f));
                _zoneBuffer.Add(Rect.MinMaxRect(
                    Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y),
                    Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y)));
            }
            return _zoneBuffer;
        }

        /// <summary>stageId 가 맞는 세트만 켜고 나머지는 끈다. null 이면 전부 끈다. 켠 세트를 돌려준다 (없으면 null).</summary>
        StageSet ActivateStageSet(string stageId)
        {
            _activeSet = null;
            if (stageSetsRoot == null) return null;

            StageSet[] sets = stageSetsRoot.GetComponentsInChildren<StageSet>(true);
            for (int i = 0; i < sets.Length; i++)
            {
                StageSet set = sets[i];
                if (set == null) continue;
                bool match = !string.IsNullOrEmpty(stageId) && set.StageId == stageId;
                set.gameObject.SetActive(match);
                if (match) _activeSet = set;
            }
            return _activeSet;
        }

        /// <summary>
        /// 장비 레이어는 Base 와 같은 1920×1080 이라 Base 렌더러의 자식으로 같은 자리·크기에 겹친다.
        /// 관객 실루엣이 그 사이(-1)에 들어가 조명 장비·케이스 뒤에 서게 된다.
        /// </summary>
        SpriteRenderer PlaceBackgroundEquipment(Sprite sprite, SpriteRenderer backdrop)
        {
            if (sprite == null || backdrop == null) return null;

            SpriteRenderer equipment = SpawnRenderer("BackgroundEquipment", backdrop.transform, sprite,
                BackgroundEquipmentOrder);
            equipment.sortingLayerID = backdrop.sortingLayerID;
            equipment.transform.localPosition = Vector3.zero;
            equipment.transform.localRotation = Quaternion.identity;
            equipment.transform.localScale = Vector3.one;
            equipment.color = backdrop.color;
            return equipment;
        }

        void PlaceForeground(Sprite sprite, string name, bool left)
        {
            if (sprite == null) return;

            Camera camera = Camera.main;
            SpriteRenderer renderer = SpawnRenderer(name, transform, sprite, foregroundSortingOrder);

            if (camera == null || !camera.orthographic)
            {
                renderer.transform.position = Vector3.zero;
                return;
            }

            float halfHeight = camera.orthographicSize;
            float halfWidth = halfHeight * camera.aspect;
            Vector3 center = camera.transform.position;
            Vector2 extents = sprite.bounds.extents;

            float x = left
                ? center.x - halfWidth + extents.x
                : center.x + halfWidth - extents.x;
            float y = center.y - halfHeight + extents.y;
            renderer.transform.position = new Vector3(x, y, 0f);
            renderer.transform.localScale = Vector3.one;
        }

        SpriteRenderer SpawnRenderer(string name, Transform parent, Sprite sprite, int sortingOrder)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            var renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = sprite;
            renderer.sortingLayerName = sortingLayer;
            renderer.sortingOrder = sortingOrder;
            _spawned.Add(renderer);
            return renderer;
        }

        void ClearSpawned()
        {
            _venue?.Dispose();
            _venue = null;
            for (int i = 0; i < _spawned.Count; i++)
            {
                if (_spawned[i] == null) continue;
                // Destroy 는 프레임 끝에 일어난다. 같은 프레임에 다른 스테이지를 그려도 겹치지 않게 먼저 끈다.
                _spawned[i].gameObject.SetActive(false);
                Destroy(_spawned[i].gameObject);
            }
            _spawned.Clear();
        }

        void CacheOriginal()
        {
            if (_cachedOriginal) return;
            _cachedOriginal = true;
            if (baseRenderer != null)
            {
                _originalBaseSprite = baseRenderer.sprite;
                _originalBaseEnabled = baseRenderer.enabled;
            }
            if (defaultLightRenderer != null) _originalLightEnabled = defaultLightRenderer.enabled;
        }

#if UNITY_EDITOR
        /// <summary>[에디터 셋업 전용]</summary>
        public void EditorConfigure(SpriteRenderer baseSprite, SpriteRenderer lights, DecorativeCrowd crowd)
        {
            baseRenderer = baseSprite;
            defaultLightRenderer = lights;
            decorativeCrowd = crowd;
        }

        /// <summary>[에디터 셋업 전용] 씬 소품 세트 루트 연결.</summary>
        public void EditorSetStageSetsRoot(Transform root) => stageSetsRoot = root;

        /// <summary>[에디터 셋업 전용] 소품 세트를 만들 때 런타임과 같은 기준점을 쓰기 위해 노출.</summary>
        public SpriteRenderer EditorBaseRenderer => baseRenderer;
        public SpriteRenderer EditorDefaultLight => defaultLightRenderer;
        public Transform EditorStageSetsRoot => stageSetsRoot;
        public int EditorLightOverlaySortingOrder => lightOverlaySortingOrder;
        public int EditorForegroundSortingOrder => foregroundSortingOrder;
        public string EditorSortingLayer => sortingLayer;
#endif
    }
}
