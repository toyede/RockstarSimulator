namespace ContextStage
{
    // Keep prefab IDs, save data and Inspector names independent of the language on screen.
    internal static class CardLingo
    {
        static readonly (string id, string ko, string en)[] Names =
        {
            ("tempo_up", "템포 올려!", "Tempo Up!"),
            ("response_call", "호응 유도", "Crowd Call"),
            ("hands_up", "손 머리 위로!", "Hands Up!"),
            ("pass_mic", "마이크 넘기기", "Pass the Mic"),
            ("guitar_solo", "기타 솔로", "Guitar Solo"),
            ("open_mosh_pit", "모쉬핏 열어!", "Open the Pit!"),
            ("draw_two", "드로우", "Draw"),
            ("reroll_hand", "리롤", "Reroll"),
            ("draw_plus", "드로우+", "Draw+"),
            ("reroll_plus", "리롤+", "Reroll+"),
            ("draw_audience_boost", "드로우: 스포트라이트", "Draw: Spotlight"),
            ("reroll_audience_boost", "리롤: 스포트라이트", "Reroll: Spotlight"),
            ("encore", "앙코르", "Encore"),
            ("stage_control", "무대 장악", "Stage Control"),
        };

        public static string Name(string id, string original)
        {
            if (!GameLanguage.English) return original;
            if (id?.StartsWith("encore_", System.StringComparison.Ordinal) == true) id = "encore";
            else if (id?.StartsWith("stage_control_", System.StringComparison.Ordinal) == true) id = "stage_control";
            foreach (var line in Names) if (id == line.id) return line.en;
            return original;
        }

        // Older show results store just the printed title, not the card ID.
        public static string SavedName(string value)
        {
            bool english = GameLanguage.English;
            foreach (var line in Names)
                if (value == line.ko || value == line.en) return english ? line.en : line.ko;
            return value;
        }

        public static string Detail(CardDefinition card, CardUpgradeModifiers upgrade, string original)
        {
            if (!GameLanguage.English) return original;
            if (card.IsEncoreFever)
                return $"Spend {card.EncoreComboCost} combo for {card.EncoreFeverDuration:0.#}s of Fever.";
            if (card.Id?.StartsWith("stage_control_", System.StringComparison.Ordinal) == true)
                return $"Give every fan +{card.AudienceReaction?.FixedReactionValue ?? 0} reaction.";
            string extra = upgrade.HasAudienceReactionBonus
                ? $" Every fan gets +{upgrade.AudienceReactionBonus} reaction." : "";
            return card.Id switch
            {
                "tempo_up" => "Pick up the pace for a calm crowd.",
                "response_call" => "Get a response from the crowd.",
                "hands_up" => "Get everyone moving together.",
                "pass_mic" => "Let the crowd sing along.",
                "guitar_solo" => "Tear into a solo for excited fans.",
                "open_mosh_pit" => "Get the pit moving.",
                "draw_two" => $"Draw {card.DrawCount + upgrade.ExtraCardsAfterUse} cards." + extra,
                "reroll_hand" => "Redraw your hand." + (upgrade.ExtraCardsAfterUse > 0
                    ? $" Draw {upgrade.ExtraCardsAfterUse} more." : "") + extra,
                "encore_base" => $"Add {card.PerformanceTimeBonusSeconds:0.#}s to the show.",
                _ => original
            };
        }
    }
}
