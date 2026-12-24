namespace SoloStone.Server.Protocol;

public static class HeroNames
{
    public static string Chinese(string id) => id switch
    {
        "HERO_01" => "战士", "HERO_02" => "萨满", "HERO_03" => "潜行者", "HERO_04" => "圣骑士",
        "HERO_05" => "猎人", "HERO_06" => "德鲁伊", "HERO_07" => "术士", "HERO_08" => "法师",
        "HERO_09" => "牧师", "HERO_10" => "恶魔猎手", "HERO_11" => "死亡骑士", _ => id
    };
}
