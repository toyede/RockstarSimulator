using UnityEditor;
using UnityEngine;

namespace ContextStage.EditorTools
{
    /// <summary>
    /// 카드 호버 미리보기(개혁안 D) 연결. 설정 에셋을 만들고 임시 아이콘(ART-05)을 넣은 뒤
    /// 기존 AudiencePreferenceHoverConfig 에 연결한다. 씬과 프리팹은 바꾸지 않는다.
    /// 여러 번 실행해도 같은 결과다.
    /// </summary>
    public static class ReactionPreviewSetup
    {
        const string HoverConfigPath = "Assets/Settings/Audience/AudiencePreferenceHoverConfig.asset";
        const string PreviewConfigPath = "Assets/Settings/Audience/AudienceReactionPreviewConfig.asset";
        const string IconFolder = "Assets/Sprites/1205_art/ART-05/";
        static readonly string[] IconNames = { "preview_like", "preview_neutral", "preview_dislike" };

        [MenuItem("Tools/Audience/Setup Reaction Preview (D)")]
        public static void Setup()
        {
            var hoverConfig = AssetDatabase.LoadAssetAtPath<AudiencePreferenceHoverConfig>(HoverConfigPath);
            if (hoverConfig == null)
            {
                Debug.LogError($"[ReactionPreviewSetup] Missing {HoverConfigPath}");
                return;
            }

            var sprites = new Sprite[IconNames.Length];
            for (int i = 0; i < IconNames.Length; i++)
            {
                string path = IconFolder + IconNames[i] + ".png";
                ConfigurePixelSprite(path);
                sprites[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (sprites[i] == null)
                {
                    Debug.LogError($"[ReactionPreviewSetup] Missing sprite {path}");
                    return;
                }
            }

            var previewConfig = AssetDatabase.LoadAssetAtPath<AudienceReactionPreviewConfig>(PreviewConfigPath);
            if (previewConfig == null)
            {
                previewConfig = ScriptableObject.CreateInstance<AudienceReactionPreviewConfig>();
                AssetDatabase.CreateAsset(previewConfig, PreviewConfigPath);
            }

            var preview = new SerializedObject(previewConfig);
            preview.FindProperty("likeSprite").objectReferenceValue = sprites[0];
            preview.FindProperty("neutralSprite").objectReferenceValue = sprites[1];
            preview.FindProperty("dislikeSprite").objectReferenceValue = sprites[2];
            preview.ApplyModifiedPropertiesWithoutUndo();

            var hover = new SerializedObject(hoverConfig);
            hover.FindProperty("reactionPreview").objectReferenceValue = previewConfig;
            hover.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(previewConfig);
            EditorUtility.SetDirty(hoverConfig);
            AssetDatabase.SaveAssets();
            Debug.Log("[ReactionPreviewSetup] Reaction preview connected.");
        }

        const string AudienceMemberPrefabPath = "Assets/Prefabs/Audience/AudienceMember.prefab";
        const string CalmMoodIconPath = "Assets/Sprites/1205_art/ART-01/mood_calm.png";
        const string HypeMoodIconPath = "Assets/Sprites/1205_art/ART-01/mood_hype.png";

        /// <summary>
        /// 개혁안 A3. 관객 팝업에 '원한 기분' 아이콘(ART-01 임시 에셋)을 넣는다.
        /// 아트가 오면 같은 경로의 그림만 바꾸면 된다. 여러 번 실행해도 같은 결과다.
        /// </summary>
        [MenuItem("Tools/Audience/Setup Wanted Mood Icons (A3)")]
        public static void SetupWantedMoodIcons()
        {
            if (!TryLoadMoodIcons(out Sprite calm, out Sprite hype)) return;

            GameObject root = PrefabUtility.LoadPrefabContents(AudienceMemberPrefabPath);
            try
            {
                var popup = root.GetComponentInChildren<AudienceReactionPopup>(true);
                if (popup == null)
                {
                    Debug.LogError($"[ReactionPreviewSetup] No AudienceReactionPopup in {AudienceMemberPrefabPath}");
                    return;
                }

                var so = new SerializedObject(popup);
                so.FindProperty("calmMoodIcon").objectReferenceValue = calm;
                so.FindProperty("excitedMoodIcon").objectReferenceValue = hype;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, AudienceMemberPrefabPath);
                Debug.Log("[ReactionPreviewSetup] Wanted mood icons assigned to the audience popup.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        const string CardBasePrefabPath = "Assets/Card_Prefab/Card_Base.prefab";
        const string SniperBadgePath = "Assets/Sprites/1212_art/special_icon.png";

        /// <summary>
        /// 개혁안 B1·B6. 카드 앞면의 '노리는 기분' 아이콘(ART-01)과 저격 카드 조준경 배지(ART-07)를
        /// Card_Base 에 넣는다. 카드 프리팹은 Card_Base 의 변형이라 함께 바뀐다. 여러 번 실행해도 같은 결과다.
        /// </summary>
        [MenuItem("Tools/Audience/Setup Card Icons (B1, B6)")]
        public static void SetupCardMoodIcons()
        {
            if (!TryLoadMoodIcons(out Sprite calm, out Sprite hype)) return;
            ConfigurePixelSprite(SniperBadgePath);
            var badge = AssetDatabase.LoadAssetAtPath<Sprite>(SniperBadgePath);
            if (badge == null)
            {
                Debug.LogError($"[ReactionPreviewSetup] Missing sprite {SniperBadgePath}");
                return;
            }

            GameObject root = PrefabUtility.LoadPrefabContents(CardBasePrefabPath);
            try
            {
                var slot = root.GetComponent<CardSlotUI>();
                if (slot == null)
                {
                    Debug.LogError($"[ReactionPreviewSetup] No CardSlotUI on {CardBasePrefabPath}");
                    return;
                }

                var so = new SerializedObject(slot);
                so.FindProperty("calmMoodIcon").objectReferenceValue = calm;
                so.FindProperty("excitedMoodIcon").objectReferenceValue = hype;
                so.FindProperty("sniperBadge").objectReferenceValue = badge;
            so.FindProperty("sniperBadgeSize").floatValue = 42f;
            so.FindProperty("sniperBadgeOffset").vector2Value = new Vector2(27f, -27f);
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, CardBasePrefabPath);
                Debug.Log("[ReactionPreviewSetup] Card mood icons and sniper badge assigned to Card_Base.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        const string MoodShiftConfigPath = "Assets/Settings/Audience/AudienceMoodShiftConfig.asset";
        const string MoodShiftFrameFolder = "Assets/Sprites/1205_art/ART-02/";
        const int MoodShiftFrameCount = 6;

        /// <summary>
        /// 개혁안 B2. 자세 변화 연출 설정 에셋을 만들고(ART-02 임시 프레임),
        /// 관객 프리팹에 AudienceMoodShiftVFX 를 붙여 연결한다. 여러 번 실행해도 같은 결과다.
        /// </summary>
        [MenuItem("Tools/Audience/Setup Mood Shift VFX (B2)")]
        public static void SetupMoodShiftVfx()
        {
            Sprite[] heatUp = LoadFrames("pose_heatup_");
            Sprite[] coolDown = LoadFrames("pose_cooldown_");
            if (heatUp == null || coolDown == null) return;

            var config = AssetDatabase.LoadAssetAtPath<AudienceMoodShiftConfig>(MoodShiftConfigPath);
            if (config == null)
            {
                config = ScriptableObject.CreateInstance<AudienceMoodShiftConfig>();
                AssetDatabase.CreateAsset(config, MoodShiftConfigPath);
            }

            var configSo = new SerializedObject(config);
            AssignArray(configSo.FindProperty("heatUpFrames"), heatUp);
            AssignArray(configSo.FindProperty("coolDownFrames"), coolDown);
            configSo.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(config);
            AssetDatabase.SaveAssets();

            GameObject root = PrefabUtility.LoadPrefabContents(AudienceMemberPrefabPath);
            try
            {
                if (root.GetComponent<AudienceMemberActor>() == null)
                {
                    Debug.LogError($"[ReactionPreviewSetup] No AudienceMemberActor on {AudienceMemberPrefabPath}");
                    return;
                }

                var vfx = root.GetComponent<AudienceMoodShiftVFX>();
                if (vfx == null) vfx = root.AddComponent<AudienceMoodShiftVFX>();
                var so = new SerializedObject(vfx);
                so.FindProperty("config").objectReferenceValue = config;
                so.ApplyModifiedPropertiesWithoutUndo();
                PrefabUtility.SaveAsPrefabAsset(root, AudienceMemberPrefabPath);
                Debug.Log("[ReactionPreviewSetup] Mood shift VFX connected to the audience prefab.");
            }
            finally
            {
                PrefabUtility.UnloadPrefabContents(root);
            }
        }

        const string ColorChipPath = "Assets/Sprites/1205_art/ART-03/color_chip.png";

        /// <summary>개혁안 B3. 첫 무대 수업의 색 칩(ART-03 임시 에셋)을 취향 확인 설정에 넣는다.</summary>
        [MenuItem("Tools/Audience/Setup Tutorial Color Chip (B3)")]
        public static void SetupTutorialColorChip()
        {
            var hoverConfig = AssetDatabase.LoadAssetAtPath<AudiencePreferenceHoverConfig>(HoverConfigPath);
            ConfigurePixelSprite(ColorChipPath);
            var chip = AssetDatabase.LoadAssetAtPath<Sprite>(ColorChipPath);
            if (hoverConfig == null || chip == null)
            {
                Debug.LogError("[ReactionPreviewSetup] Missing hover config or ART-03 color chip.");
                return;
            }

            var so = new SerializedObject(hoverConfig);
            so.FindProperty("colorChip").objectReferenceValue = chip;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(hoverConfig);
            AssetDatabase.SaveAssets();
            Debug.Log("[ReactionPreviewSetup] Tutorial color chip assigned.");
        }

        const string FieldGuideArtPath = "Assets/Resources/TutorialGuide/ReadTheRoomArt.asset";
        const string PortraitFolder = "Assets/Sprites/1205_art/ART-04/";

        // B4: 공연 수첩 '관객 읽기' 쪽 그림. ART-04 초상(임시)과 ART-01 기분 아이콘을 묶는다.
        [MenuItem("Tools/Audience/Setup Field Guide Art (B4)")]
        public static void SetupFieldGuideArt()
        {
            var hoverConfig = AssetDatabase.LoadAssetAtPath<AudiencePreferenceHoverConfig>(HoverConfigPath);
            if (hoverConfig == null || !TryLoadMoodIcons(out Sprite calm, out Sprite hype))
            {
                Debug.LogError("[ReactionPreviewSetup] Missing hover config or ART-01 mood icons.");
                return;
            }

            var art = AssetDatabase.LoadAssetAtPath<PerformanceFieldGuideArt>(FieldGuideArtPath);
            if (art == null)
            {
                art = ScriptableObject.CreateInstance<PerformanceFieldGuideArt>();
                AssetDatabase.CreateAsset(art, FieldGuideArtPath);
            }

            string[] keys = { "chill", "singalong", "mosh" };
            CrowdPreference[] preferences = { CrowdPreference.Chill, CrowdPreference.Singalong, CrowdPreference.Mosh };
            var so = new SerializedObject(art);
            var outfits = so.FindProperty("outfits");
            outfits.arraySize = keys.Length;
            for (int i = 0; i < keys.Length; i++)
            {
                Sprite fox = LoadPortrait($"portrait_{keys[i]}_fox_calm");
                Sprite bear = LoadPortrait($"portrait_{keys[i]}_bear_calm");
                Sprite excited = LoadPortrait($"portrait_{keys[i]}_hype");
                if (fox == null || bear == null || excited == null) return;
                var outfit = outfits.GetArrayElementAtIndex(i);
                outfit.FindPropertyRelative("preference").enumValueIndex = (int)preferences[i];
                outfit.FindPropertyRelative("firstAnimal").objectReferenceValue = fox;
                outfit.FindPropertyRelative("secondAnimal").objectReferenceValue = bear;
                outfit.FindPropertyRelative("excited").objectReferenceValue = excited;
            }
            so.FindProperty("preferenceColors").objectReferenceValue = hoverConfig;
            so.FindProperty("calmMoodIcon").objectReferenceValue = calm;
            so.FindProperty("excitedMoodIcon").objectReferenceValue = hype;
            so.ApplyModifiedPropertiesWithoutUndo();
            EditorUtility.SetDirty(art);
            AssetDatabase.SaveAssets();
            Debug.Log("[ReactionPreviewSetup] Field guide art ready: " + FieldGuideArtPath);
        }

        static Sprite LoadPortrait(string name)
        {
            string path = PortraitFolder + name + ".png";
            ConfigurePixelSprite(path);
            var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path);
            if (sprite == null) Debug.LogError($"[ReactionPreviewSetup] Missing sprite {path}");
            return sprite;
        }

        static Sprite[] LoadFrames(string prefix)
        {
            var frames = new Sprite[MoodShiftFrameCount];
            for (int i = 0; i < frames.Length; i++)
            {
                string path = $"{MoodShiftFrameFolder}{prefix}{i:0000}.png";
                ConfigurePixelSprite(path);
                frames[i] = AssetDatabase.LoadAssetAtPath<Sprite>(path);
                if (frames[i] != null) continue;
                Debug.LogError($"[ReactionPreviewSetup] Missing sprite {path}");
                return null;
            }
            return frames;
        }

        static void AssignArray(SerializedProperty array, Sprite[] sprites)
        {
            array.arraySize = sprites.Length;
            for (int i = 0; i < sprites.Length; i++)
                array.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
        }

        internal static bool TryLoadMoodIcons(out Sprite calm, out Sprite hype)
        {
            ConfigurePixelSprite(CalmMoodIconPath);
            ConfigurePixelSprite(HypeMoodIconPath);
            calm = AssetDatabase.LoadAssetAtPath<Sprite>(CalmMoodIconPath);
            hype = AssetDatabase.LoadAssetAtPath<Sprite>(HypeMoodIconPath);
            if (calm != null && hype != null) return true;
            Debug.LogError("[ReactionPreviewSetup] Missing ART-01 mood icon sprites.");
            return false;
        }

        // 임시 픽셀 아이콘: Point 필터, 무압축, PPU 100, 단일 스프라이트.
        static void ConfigurePixelSprite(string path)
        {
            if (!(AssetImporter.GetAtPath(path) is TextureImporter importer)) return;
            bool changed = importer.textureType != TextureImporterType.Sprite ||
                           importer.spriteImportMode != SpriteImportMode.Single ||
                           importer.filterMode != FilterMode.Point ||
                           importer.textureCompression != TextureImporterCompression.Uncompressed ||
                           !Mathf.Approximately(importer.spritePixelsPerUnit, 100f) ||
                           importer.mipmapEnabled;
            if (!changed) return;

            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
            importer.filterMode = FilterMode.Point;
            importer.textureCompression = TextureImporterCompression.Uncompressed;
            importer.spritePixelsPerUnit = 100f;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }
    }
}
