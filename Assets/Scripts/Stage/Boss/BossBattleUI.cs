using System.Collections;
using GameJamKit;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ContextStage
{
    /// <summary>
    /// 보스전 HUD: 상단 팬 쟁탈 바(우리 | 라이벌) + 드레인 카운트다운. 미션은 StageEventNoticeUI에서 공통으로 표시한다.
    /// 런타임에 스스로 만들고 EventBus 만 구독한다 (룰 참조 없음). 랭크·점수·시간 HUD 는 그대로 보인다.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class BossBattleUI : MonoBehaviour
    {
        [SerializeField, Tooltip("한글 폰트. 비우면 DialogueCatalog 스타일 폰트")] TMP_FontAsset font;
        [SerializeField] string rivalName = "LUX//FAUNA";
        [SerializeField] string ourName = "RACCOON ROLL";
        [SerializeField] Color rivalColor = new Color32(0xF0, 0x4F, 0x78, 0xFF);
        [SerializeField] Color ourColor = new Color32(0x30, 0xE1, 0xB9, 0xFF);
        [SerializeField] Color revengeColor = new Color32(0xB0, 0x3C, 0xFF, 0xFF);
        [SerializeField] Color warningColor = new Color32(0xEA, 0x4F, 0x36, 0xFF);
        [SerializeField] Color successColor = new Color32(0x30, 0xE1, 0xB9, 0xFF);
        [SerializeField, Min(0f), Tooltip("바가 목표값을 따라가는 속도")] float fillLerpSpeed = 6f;
        [SerializeField, Tooltip("상단에서의 위치(px, 1080 기준)")] float topOffset = 54f;
        [SerializeField] Sprite fanBarBack;
        [SerializeField] Sprite fanBarOurs;
        [SerializeField] Sprite fanBarRival;

        Canvas _canvas;
        Image _barBack;
        Image _rivalFill;
        Image _ourFill;
        Image _fanLossTrail;
        RectTransform _fanLossClip;
        TMP_Text _fanTransferText;
        float _fanFeedbackAge = -1f;
        bool _balanceInitialized;
        bool _hasFans = true;
        float _drainAccent;
        TMP_Text _rivalText;
        TMP_Text _ourText;
        TMP_Text _rivalCountText;
        TMP_Text _ourCountText;
        TMP_Text _revengeTag;
        TMP_Text _drainText;
        TMP_Text _drainPopup;
        TMP_Text _bigText;
        bool _paused;
        int _bigVersion;


        float _targetRivalRatio = 1f;
        bool _revenge;
        Coroutine _popupRoutine;

        void OnEnable()
        {
            EventBus.Subscribe<BossFanBalanceChanged>(OnBalance);
            EventBus.Subscribe<BossFanMoved>(OnFanMoved);
            EventBus.Subscribe<BossDrainCountdown>(OnDrainCountdown);
            EventBus.Subscribe<BossDrainApplied>(OnDrainApplied);
            EventBus.Subscribe<BossRevengeChanged>(OnRevenge);
            EventBus.Subscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Subscribe<StageRuntimeApplied>(OnStageApplied);
        }

        void OnDisable()
        {
            EventBus.Unsubscribe<BossFanBalanceChanged>(OnBalance);
            EventBus.Unsubscribe<BossFanMoved>(OnFanMoved);
            EventBus.Unsubscribe<BossDrainCountdown>(OnDrainCountdown);
            EventBus.Unsubscribe<BossDrainApplied>(OnDrainApplied);
            EventBus.Unsubscribe<BossRevengeChanged>(OnRevenge);
            EventBus.Unsubscribe<GameStateChanged>(OnGameStateChanged);
            EventBus.Unsubscribe<StageRuntimeApplied>(OnStageApplied);
            ResetView();
        }

        void Update()
        {
            if (_rivalFill == null) return;

            if (_paused) return;
            if (_fanFeedbackAge >= 0f)
            {
                _fanFeedbackAge += Time.deltaTime;
                _fanLossTrail.color = new Color(1f, 1f, 1f, .35f * Mathf.Clamp01(1f - _fanFeedbackAge / .35f));
                Color c = _fanTransferText.color;
                c.a = Mathf.Clamp01(1f - _fanFeedbackAge / .85f);
                _fanTransferText.color = c;
                if (_fanFeedbackAge >= .85f) _fanFeedbackAge = -1f;
            }
            _rivalFill.fillAmount = fillLerpSpeed <= 0f
                ? _targetRivalRatio
                : Mathf.MoveTowards(_rivalFill.fillAmount, _targetRivalRatio, fillLerpSpeed * Time.deltaTime);
            _ourFill.fillAmount = 1f - _rivalFill.fillAmount;
            if (!_hasFans) _ourFill.fillAmount = _rivalFill.fillAmount = 0f;
            _drainAccent = Mathf.Max(0f, _drainAccent - Time.deltaTime * 2f);
            _rivalText.color = Color.Lerp(Color.white, warningColor, _drainAccent);

        }

        // ---------------- 이벤트 ----------------

        void OnBalance(BossFanBalanceChanged e)
        {
            EnsureView();
            _canvas.gameObject.SetActive(!_paused);
            _targetRivalRatio = e.RivalRatio;
            _hasFans = e.Total > 0;
            if (!_balanceInitialized)
            {
                _rivalFill.fillAmount = _targetRivalRatio;
                _ourFill.fillAmount = 1f - _targetRivalRatio;
                _balanceInitialized = true;
            }
            if (e.Total <= 0) { _rivalFill.fillAmount = _ourFill.fillAmount = 0f; }
            _rivalText.text = rivalName;
            _ourText.text = ourName;
            _rivalCountText.text = GameLanguage.Pick($"{e.Rival}명", e.Rival.ToString());
            _ourCountText.text = GameLanguage.Pick($"{e.Ours}명", e.Ours.ToString());
            _revenge = e.Revenge;
            _revengeTag.gameObject.SetActive(_revenge);
        }

        void OnFanMoved(BossFanMoved e)
        {
            if (e.Count <= 0) return;
            EnsureView();
            _fanFeedbackAge = 0f;
            _fanLossTrail.sprite = e.ToRival ? _ourFill.sprite : _rivalFill.sprite;
            _fanLossTrail.fillAmount = 1f;
            // 실제로 잃은 구간만 잘라 보여준다. 아트 전체를 좁은 구간으로 늘리지 않는다.
            int total = e.OursNow + e.RivalNow;
            float currentBoundary = total > 0 ? (float)e.OursNow / total : 0f;
            float previousBoundary = total > 0
                ? Mathf.Clamp01((float)(e.OursNow + (e.ToRival ? e.Count : -e.Count)) / total) : 0f;
            float left = Mathf.Min(currentBoundary, previousBoundary);
            float right = Mathf.Max(currentBoundary, previousBoundary);
            _fanLossClip.anchorMin = new Vector2(left, 0f);
            _fanLossClip.anchorMax = new Vector2(right, 1f);
            _fanLossClip.offsetMin = _fanLossClip.offsetMax = Vector2.zero;
            float barWidth = ((RectTransform)_barBack.transform).rect.width;
            _fanLossTrail.rectTransform.offsetMin = new Vector2(-left * barWidth, 0f);
            _fanLossTrail.rectTransform.offsetMax = new Vector2((1f - right) * barWidth, 0f);
            _fanLossTrail.color = new Color(1, 1, 1, .35f);
            _fanTransferText.text = e.ToRival
                ? GameLanguage.Pick($"우리 팬 −{e.Count} → {rivalName}", $"Us −{e.Count} → {rivalName}")
                : GameLanguage.Pick($"{rivalName} 팬 −{e.Count} → 우리 +{e.Count}", $"{rivalName} −{e.Count} → Us +{e.Count}");
            _fanTransferText.color = e.ToRival ? warningColor : successColor;
        }

        void OnDrainCountdown(BossDrainCountdown e)
        {
            if (_drainText == null) return;
            _drainText.text = e.Active
                ? GameLanguage.Pick($"다음 점수 감소까지 {Mathf.CeilToInt(e.Remaining) / 60:00}:{Mathf.CeilToInt(e.Remaining) % 60:00} · −{e.Amount:N0}점", $"Drain in {Mathf.CeilToInt(e.Remaining) / 60:00}:{Mathf.CeilToInt(e.Remaining) % 60:00} · -{e.Amount:N0} pts")
                : GameLanguage.Pick("라이벌 팬 없음 · 점수 감소 정지", "No rival fans · Drain paused");
            _drainText.color = e.Active && e.Remaining <= 2f
                ? Color.Lerp(warningColor, Color.white, .2f + .2f * Mathf.Sin(Time.time * 10f))
                : new Color(1f, 1f, 1f, 0.9f);
        }

        void OnDrainApplied(BossDrainApplied e)
        {
            EnsureView();
            if (e.Amount <= 0) return;
            _drainAccent = 1f;
            // ScoreUI가 있는 실제 공연에서는 숫자를 점수 옆에서 한 번만 보여준다.
            if (ScoreUI.HasDrainFeedback) return;
            _drainPopup.text = GameLanguage.Pick($"−{e.Amount:N0}점", $"-{e.Amount:N0} pts");
            _drainPopup.gameObject.SetActive(true);
            if (_popupRoutine != null) StopCoroutine(_popupRoutine);
            _popupRoutine = StartCoroutine(DrainPopup());
        }

        IEnumerator DrainPopup()
        {
            RectTransform rect = _drainPopup.rectTransform;
            Vector2 basePos = new Vector2(0f, -topOffset - 60f);
            float elapsed = 0f;
            const float duration = 0.8f;
            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = Mathf.Clamp01(elapsed / duration);
                rect.anchoredPosition = basePos + new Vector2(0f, -30f * t);
                _drainPopup.color = new Color(warningColor.r, warningColor.g, warningColor.b, 1f - t * t);
                yield return null;
            }
            _drainPopup.gameObject.SetActive(false);
            _popupRoutine = null;
        }

        void OnRevenge(BossRevengeChanged e)
        {
            EnsureView();
            _revenge = e.Active;
            _revengeTag.gameObject.SetActive(_revenge);
            if (e.Active) ShowBig("REVENGE TIME!", revengeColor, 1.6f);
        }

        // 룰의 OnActivate가 StageRuntimeApplied보다 먼저 초기 팬 비율을 발행한다.
        // 그 확정값을 뒤늦은 화면 초기화가 100% 라이벌로 되돌리면 안 된다.
        void OnStageApplied(StageRuntimeApplied e) => ResetView(e.Stage == null || !e.Stage.IsBoss);

        void ResetView(bool clearBalance = true)
        {
            StopAllCoroutines(); _popupRoutine = null; _bigVersion++;
            _paused = false;
            if (clearBalance) { _targetRivalRatio = 1f; _revenge = false; _balanceInitialized = false; }
            _drainAccent = 0f;
            _fanFeedbackAge = -1f;
            if (_fanLossTrail != null) _fanLossTrail.color = Color.clear;
            if (_fanTransferText != null) _fanTransferText.text = "";
            if (_bigText != null) _bigText.gameObject.SetActive(false);
            if (_drainPopup != null) _drainPopup.gameObject.SetActive(false);
            if (_canvas != null) _canvas.gameObject.SetActive(false);
        }

        void OnGameStateChanged(GameStateChanged e)
        {
            if (e.Current == GameState.GameOver || e.Current == GameState.Ready) { ResetView(e.Current == GameState.GameOver); return; }
            _paused = e.Current == GameState.Paused;
            if (_canvas != null) _canvas.gameObject.SetActive(!_paused && StageRuntimeDirector.CurrentStage != null && StageRuntimeDirector.CurrentStage.IsBoss);
        }

        // ---------------- 표시 ----------------

        void ShowBig(string text, Color color, float hold)
        {
            _bigText.text = text;
            _bigText.color = color;
            _bigText.gameObject.SetActive(true);
            StartCoroutine(HideBigAfter(hold, ++_bigVersion));
        }

        IEnumerator HideBigAfter(float seconds, int version)
        {
            yield return new WaitForSecondsRealtime(seconds);
            if (_bigText != null && version == _bigVersion) _bigText.gameObject.SetActive(false);
        }

        void EnsureView()
        {
            if (_canvas != null) return;

            TMP_FontAsset resolvedFont = font;
            if (resolvedFont == null)
            {
                DialogueCatalog catalog = DialogueCatalog.LoadDefault();
                if (catalog != null && catalog.Style != null) resolvedFont = catalog.Style.Font;
            }

            var canvasObject = new GameObject("BossBattleCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasObject.transform.SetParent(transform, false);
            _canvas = canvasObject.GetComponent<Canvas>();
            _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            _canvas.sortingOrder = 155;
            var scaler = canvasObject.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            // 아트 원본 202×10의 정수 3배. 채움 원본의 투명 테두리로 프레임을 보존한다.
            RectTransform bar = CreateRect(canvasObject.transform, "FanBar", new Vector2(0.5f, 1f), new Vector2(0f, -topOffset), new Vector2(606f, 30f));
            _barBack = bar.gameObject.AddComponent<Image>();
            _barBack.sprite = fanBarBack != null ? fanBarBack : CreateSolidSprite();
            _barBack.color = fanBarBack != null ? Color.white : Color.black;
            _barBack.raycastTarget = false;

            _ourFill = CreateFanFill(bar, "OurFill", fanBarOurs, ourColor, 0);

            var fillObject = new GameObject("RivalFill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var fillRect = fillObject.GetComponent<RectTransform>();
            fillRect.SetParent(bar, false);
            fillRect.anchorMin = Vector2.zero;
            fillRect.anchorMax = Vector2.one;
            fillRect.offsetMin = Vector2.zero;
            fillRect.offsetMax = Vector2.zero;
            _rivalFill = fillObject.GetComponent<Image>();
            _rivalFill.sprite = fanBarRival != null ? fanBarRival : CreateSolidSprite();
            _rivalFill.type = Image.Type.Filled;
            _rivalFill.fillMethod = Image.FillMethod.Horizontal;
            _rivalFill.fillOrigin = 1;
            _rivalFill.fillAmount = 1f;
            _rivalFill.color = fanBarRival != null ? Color.white : rivalColor;
            _rivalFill.raycastTarget = false;

            _fanLossClip = CreateRect(bar, "FanLossClip", Vector2.zero, Vector2.zero, Vector2.zero);
            _fanLossClip.gameObject.AddComponent<RectMask2D>();
            _fanLossTrail = CreateFanFill(_fanLossClip, "FanLossTrail", fanBarRival, Color.white, 1);
            _fanLossTrail.color = Color.clear;
            _fanTransferText = CreateText(bar, "FanTransfer", resolvedFont, 22f, TextAlignmentOptions.Center, successColor);
            SetRect(_fanTransferText.rectTransform, new Vector2(.5f, 0f), new Vector2(.5f, 0f),
                new Vector2(.5f, 1f), new Vector2(0, -34f), new Vector2(750f, 32f));
            _fanTransferText.text = "";

            _rivalText = CreateText(bar, "Rival", resolvedFont, 22f, TextAlignmentOptions.MidlineLeft, Color.white);
            SetRect(_rivalText.rectTransform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(0f, .5f), new Vector2(14f, 0f), new Vector2(250f, 36f));
            _ourText = CreateText(bar, "Ours", resolvedFont, 22f, TextAlignmentOptions.MidlineRight, Color.white);
            SetRect(_ourText.rectTransform, new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(1f, .5f), new Vector2(-14f, 0f), new Vector2(250f, 36f));
            _rivalCountText = CreateText(bar, "RivalCount", resolvedFont, 20f, TextAlignmentOptions.MidlineLeft, rivalColor);
            SetRect(_rivalCountText.rectTransform, new Vector2(1f, .5f), new Vector2(1f, .5f), new Vector2(0f, 1f), new Vector2(14f, -20f), new Vector2(120f, 28f));
            _ourCountText = CreateText(bar, "OurCount", resolvedFont, 20f, TextAlignmentOptions.MidlineRight, ourColor);
            SetRect(_ourCountText.rectTransform, new Vector2(0f, .5f), new Vector2(0f, .5f), new Vector2(1f, 1f), new Vector2(-14f, -20f), new Vector2(120f, 28f));
            _revengeTag = CreateText(bar, "Revenge", resolvedFont, 20f, TextAlignmentOptions.Center, revengeColor);
            SetRect(_revengeTag.rectTransform, new Vector2(.5f,1f), new Vector2(.5f,1f), new Vector2(.5f,0f), new Vector2(0f,4f), new Vector2(300f,26f));
            _revengeTag.text = "REVENGE TIME!";
            _revengeTag.gameObject.SetActive(false);

            _drainText = CreateText(bar, "Drain", resolvedFont, 20f, TextAlignmentOptions.Center, new Color(1f, 1f, 1f, 0.85f));
            SetRect(_drainText.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(600f, 28f));
            _drainText.text = "";

            _drainPopup = CreateText(canvasObject.transform, "DrainPopup", resolvedFont, 44f, TextAlignmentOptions.Center, warningColor);
            SetRect(_drainPopup.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -topOffset - 60f), new Vector2(400f, 60f));
            _drainPopup.fontStyle = FontStyles.Bold;
            _drainPopup.gameObject.SetActive(false);

            // 미션만 좌측 중단으로 이동. 상단 팬 게이지 배치는 유지한다.

            // 큰 자막 (예고 · REVENGE)
            _bigText = CreateText(canvasObject.transform, "Big", resolvedFont, 56f, TextAlignmentOptions.Center, successColor);
            SetRect(_bigText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1400f, 90f));
            _bigText.outlineWidth = 0.25f;
            _bigText.outlineColor = new Color32(0x16, 0x12, 0x1C, 0xFF);
            _bigText.gameObject.SetActive(false);
        }


        static RectTransform CreateRect(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rect = go.GetComponent<RectTransform>();
            rect.SetParent(parent, false);
            SetRect(rect, anchor, anchor, new Vector2(0.5f, 1f), position, size);
            return rect;
        }

        static Image CreateFanFill(RectTransform parent, string name, Sprite sprite, Color fallback, int origin)
        {
            var rect = CreateRect(parent, name, Vector2.zero, Vector2.zero, Vector2.zero);
            rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
            rect.offsetMin = rect.offsetMax = Vector2.zero;
            var image = rect.gameObject.AddComponent<Image>();
            image.sprite = sprite != null ? sprite : CreateSolidSprite();
            image.color = sprite != null ? Color.white : fallback;
            image.type = Image.Type.Filled; image.fillMethod = Image.FillMethod.Horizontal;
            image.fillOrigin = origin; image.fillAmount = 0f; image.raycastTarget = false;
            return image;
        }

        static TMP_Text CreateText(Transform parent, string name, TMP_FontAsset font, float size, TextAlignmentOptions alignment, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            go.transform.SetParent(parent, false);
            var text = go.GetComponent<TextMeshProUGUI>();
            if (font != null) text.font = font;
            text.fontSize = size;
            text.alignment = alignment;
            text.color = color;
            text.raycastTarget = false;
            text.textWrappingMode = TextWrappingModes.Normal;
            text.outlineWidth = 0.15f;
            text.outlineColor = new Color32(0x16, 0x12, 0x1C, 0xFF);
            return text;
        }

        static void SetRect(RectTransform rect, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot, Vector2 position, Vector2 size)
        {
            rect.anchorMin = anchorMin;
            rect.anchorMax = anchorMax;
            rect.pivot = pivot;
            rect.anchoredPosition = position;
            rect.sizeDelta = size;
        }

        static Sprite CreateSolidSprite()
        {
            var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
            tex.SetPixels32(new[] { new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255), new Color32(255, 255, 255, 255) });
            tex.Apply();
            var sprite = Sprite.Create(tex, new Rect(0, 0, 2, 2), new Vector2(0.5f, 0.5f), 2f);
            sprite.hideFlags = HideFlags.HideAndDontSave;
            return sprite;
        }

#if UNITY_EDITOR
        /// <summary>[에디터 셋업 전용]</summary>
        public void EditorConfigure(TMP_FontAsset fontAsset, string name, int unused = 0)
        {
            font = fontAsset;
            if (!string.IsNullOrEmpty(name)) rivalName = name;
        }
#endif
    }
}
