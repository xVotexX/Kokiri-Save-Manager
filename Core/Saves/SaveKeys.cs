namespace Kokiri_Save_Manager.Core.Saves;

/// <summary>
/// Field keys the manager reads. Keys are Murmur3 hashes of field names (see <see cref="Murmur3"/>);
/// fields whose real name is not known are given by their hash.
/// </summary>
public static class SaveKeys
{
    private static uint Name(string name) => Murmur3.HashName(name);

    public static class Caption
    {
        public static readonly uint IsAutoSave = Name("CaptionData.IsAutoSave");
        public static readonly uint Life = Name("CaptionData.Life");
        public static readonly uint MaxLife = Name("CaptionData.MaxLife");
        public static readonly uint LocationName = Name("CaptionData.LocationName");
        public static readonly uint ScreenShot = Name("CaptionData.ScreenShot");
        public static readonly uint CurrentRupee = Name("CaptionData.CurrentRupee");

        // Save time (local time of the console/emulator). Names unknown.
        public const uint Year = 0x9811A3F7;
        public const uint Month = 0xDFD840D3;
        public const uint Day = 0xBD46F485;
        public const uint Hour = 0x23F3D75E;
        public const uint Minute = 0x27853BF7;
        public const uint Second = 0x5EE50BED;

        /// <summary>String64 like "KakarikoVillage/KakarikoVillage_Child". Name unknown.</summary>
        public const uint ScenePath = 0x0CCCC6CD;
    }

    public static class Progress
    {
        public static readonly uint Life = Name("PlayerStatus.Life");
        public static readonly uint MaxLife = Name("PlayerStatus.MaxLife");
        public static readonly uint CurrentRupee = Name("PlayerStatus.CurrentRupee");

        /// <summary>Gold Skulltula tokens (0–100).</summary>
        public static readonly uint GoldSkulltulas = Name("PouchData.Item_Token_Gold.StockNum");

        /// <summary>Pieces of heart held towards the next container (0–3).</summary>
        public static readonly uint HeartPieces = Name("PouchData.Obj_Heart_Piece.StockNum");

        /// <summary>Wallet capacity (200 / 500 / 1000). Name unknown (the reference editor calls it "Rupee Limit").</summary>
        public const uint RupeeLimit = 0xE0010A50;

        /// <summary>Kokiri's Emerald, Goron's Ruby, Zora's Sapphire (0 or 1 each).</summary>
        public static readonly uint[] SpiritualStones =
        [
            Name("PouchData.Item_Stone_Forest.StockNum"),
            Name("PouchData.Item_Stone_Fire.StockNum"),
            Name("PouchData.Item_Stone_Water.StockNum"),
        ];

        /// <summary>
        /// The six medallions (0 or 1 each): Forest, Fire, Water, Shadow, Spirit, Light. The quest status shows
        /// them on fixed places – see Views/Controls/QuestStatus.
        /// </summary>
        public static readonly uint[] Medallions =
        [
            Name("PouchData.Item_Medal_Forest.StockNum"),
            Name("PouchData.Item_Medal_Fire.StockNum"),
            Name("PouchData.Item_Medal_Water.StockNum"),
            Name("PouchData.Item_Medal_Shadow.StockNum"),
            Name("PouchData.Item_Medal_Spirit.StockNum"),
            Name("PouchData.Item_Medal_Light.StockNum"),
        ];

        /// <summary>Current area + era, e.g. "KakarikoVillage_Child".</summary>
        public static readonly uint CurrentArea = Name("Sequence_CurrentBanc");

        /// <summary>Equipped sword now ("Weapon_Sword_Kokiri" = child, Master / Biggoron = adult) and that of the other era.</summary>
        public static readonly uint EquipWeapon = Name("PlayerStatus.EquipWeapon");
        public static readonly uint AnotherEraEquipWeapon = Name("PlayerStatus.AnotherEraEquipWeapon");

        /// <summary>Bool, name unknown: true in every child slot, false in every adult slot seen so far – only compared, not used.</summary>
        public const uint ChildFlagCandidate = 0xCEA220D3;
    }
}
