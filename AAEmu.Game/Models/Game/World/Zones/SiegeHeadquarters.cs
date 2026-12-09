namespace AAEmu.Game.Models.Game.World.Zones;

/// <summary>A siege headquarters position: the bound offense camp or the defense lodestone.</summary>
public readonly record struct SiegeHeadquarters(uint ObjId, float X, float Y, float Z);
