using AAEmu.Game.Models.StaticValues;

namespace AAEmu.Game.Models.Game.Items.Templates;

public class ItemTemplate
{
    public virtual Type ClassType => typeof(Item);

    public uint Id { get; set; }
    /// <summary>
    /// Original Korean name is stored here, use LocalizationManager to get the names for other languages
    /// </summary>
    public string Name { get; set; }
    public int CategoryId { get; set; }
    public int Level { get; set; }
    public int Price { get; set; }
    public int Refund { get; set; }
    public ItemBindType BindType { get; set; }
    public int PickupLimit { get; set; }
    public int MaxCount { get; set; }
    public bool Sellable { get; set; }
    public uint UseSkillId { get; set; }
    public bool UseSkillAsReagent { get; set; }
    public ItemImplEnum ImplId { get; set; }
    public uint BuffId { get; set; }
    public bool Gradable { get; set; }
    public bool LootMulti { get; set; }
    public uint LootQuestId { get; set; }
    public int HonorPrice { get; set; }
    public int ExpAbsLifetime { get; set; }
    public int ExpOnlineLifetime { get; set; }
    public int ExpDate { get; set; } // DateTime in 1.2, int in 3.0.3.0
    public int LevelRequirement { get; set; }
    public int AuctionCategoryA { get; set; }
    public int AuctionCategoryB { get; set; }
    public int AuctionCategoryC { get; set; }
    public int LevelLimit { get; set; }

    /// <summary>
    /// Highest item grade this template can be regraded to, or <c>-1</c> when the item data
    /// does not define a per-item cap.
    /// </summary>
    public int MaxEnchantableGrade { get; set; } = -1;
    public int FixedGrade { get; set; }
    public bool Disenchantable { get; set; }
    public int LivingPointPrice { get; set; }
    public byte CharGender { get; set; }
    public uint SpecialtyZoneId { get; set; }
    public AuctionSettings AuctionSettings { get; set; }

    // Helpers
    public string searchString { get; set; }

    public ItemTemplate()
    {
        AuctionSettings = new AuctionSettings(0, 0, 0, 0, true); // Инициализация AuctionSettings
    }
}
