using SimCore.Content;

namespace Utopia.Presentation
{
    /// <summary>
    /// 表现层文案(M0 临时本地化:内容表名键尚未随 DTO 暴露,按内容 ID 映射)。
    /// 未收录的内容回退为 "物品 #句柄" 形式,便于后续接入正式 l10n 表。
    /// </summary>
    public static class GameText
    {
        public static string ItemName(ContentDB? content, int itemId)
        {
            if (content == null || itemId <= 0) return "物品";
            ushort id = (ushort)itemId;
            if (content.ItemIdOf("item:berry") == id) return "浆果";
            if (content.ItemIdOf("item:berry_seed") == id) return "浆果种子";
            if (content.ItemIdOf("item:gold") == id) return "金币";
            if (content.ItemIdOf("item:iron_ingot") == id) return "铁锭";
            if (content.ItemIdOf("item:stone_ore") == id) return "石块";
            if (content.ItemIdOf("item:stone_pickaxe") == id) return "石镐";
            if (content.ItemIdOf("item:capture_net") == id) return "捕兽网";
            if (content.ItemIdOf("item:wood") == id) return "木材";
            if (content.ItemIdOf("item:fiber") == id) return "纤维";
            if (content.ItemIdOf("item:iron_ore") == id) return "铁矿石";
            if (content.ItemIdOf("item:iron_sword") == id) return "铁剑";
            if (content.ItemIdOf("item:iron_armor") == id) return "铁甲";
            if (content.ItemIdOf("item:leather_armor") == id) return "皮甲";
            if (content.ItemIdOf("item:forge_kit") == id) return "锻造工具";
            if (content.ItemIdOf("item:book_smithing") == id) return "《锻造入门》";
            if (content.ItemIdOf("item:book_herbalism") == id) return "《草药学》";
            if (content.ItemIdOf("item:wood_floor") == id) return "木地板";
            if (content.ItemIdOf("item:stone_block") == id) return "石砖";
            if (content.ItemIdOf("item:campfire") == id) return "篝火";
            if (content.ItemIdOf("item:bandage") == id) return "绷带";
            if (content.ItemIdOf("item:spring_water") == id) return "泉水";
            if (content.ItemIdOf("item:lucky_charm") == id) return "幸运护符";
            if (content.ItemIdOf("item:herbal_salve") == id) return "草药膏";
            return $"物品 #{id}";
        }

        /// <summary>配方名称(按产物名回退)。</summary>
        public static string RecipeName(ContentDB? content, ushort recipeId)
        {
            if (content == null) return "配方";
            if (content.TryGetRecipe(recipeId, out RecipeDto recipe))
                return ItemName(content, recipe.Output.ItemId) + "配方";
            return $"配方 #{recipeId}";
        }

        public static string SkillName(ContentDB? content, int skillId)
        {
            if (content == null || skillId <= 0) return "技能";
            ushort id = (ushort)skillId;
            if (content.SkillIdOf("skill:firebolt") == id) return "火球术";
            if (content.SkillIdOf("skill:gathering") == id) return "采集";
            if (content.SkillIdOf("skill:farming") == id) return "耕作";
            return $"技能 #{id}";
        }

        public static string RaceName(ContentDB? content, ushort raceId)
        {
            if (content == null || raceId == 0) return "生物";
            if (content.RaceIdOf("race:human") == raceId) return "人类";
            if (content.RaceIdOf("race:goblin") == raceId) return "哥布林";
            return $"种族 #{raceId}";
        }

        public static string PhaseName(int phase)
        {
            return phase switch
            {
                0 => "黎明",
                1 => "白天",
                2 => "黄昏",
                3 => "夜晚",
                _ => "白天",
            };
        }

        public static string TerrainName(ushort block)
        {
            return block switch
            {
                0 => "空地",
                1 => "草地",
                2 => "石头",
                3 => "浆果丛",
                4 => "矿脉",
                5 => "木地板",
                6 => "篝火",
                7 => "石砖",
                8 => "倒木",
                9 => "泉水",
                _ => "地面",
            };
        }
    }
}
