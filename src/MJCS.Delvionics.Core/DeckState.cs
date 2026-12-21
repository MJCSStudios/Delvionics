namespace MJCS.Delvionics.Core;

/// <summary>Latest game sample. Missing telemetry remains null. Percentages range from zero to 100.</summary>
public sealed record DeckState
{
    /// <summary>Connected reported by the game.</summary>
    public bool Connected { get; init; }
    /// <summary>Ship reported by the game.</summary>
    public string Ship { get; init; } = string.Empty;
    /// <summary>Pilot reported by the game.</summary>
    public string Pilot { get; init; } = string.Empty;
    /// <summary>Mission reported by the game.</summary>
    public string Mission { get; init; } = string.Empty;
    /// <summary>Location reported by the game.</summary>
    public string Location { get; init; } = string.Empty;
    /// <summary>GameState reported by the game.</summary>
    public string GameState { get; init; } = string.Empty;
    /// <summary>MasterMode reported by the game.</summary>
    public string MasterMode { get; init; } = string.Empty;
    /// <summary>OperatorMode reported by the game.</summary>
    public string OperatorMode { get; init; } = string.Empty;
    /// <summary>QuantumState reported by the game.</summary>
    public string QuantumState { get; init; } = string.Empty;
    /// <summary>Heading reported by the game.</summary>
    public double? Heading { get; init; }
    /// <summary>Speed reported by the game.</summary>
    public double? Speed { get; init; }
    /// <summary>Altitude reported by the game.</summary>
    public double? Altitude { get; init; }
    /// <summary>RadarAltitude reported by the game.</summary>
    public double? RadarAltitude { get; init; }
    /// <summary>VerticalSpeed reported by the game.</summary>
    public double? VerticalSpeed { get; init; }
    /// <summary>Density reported by the game.</summary>
    public double? Density { get; init; }
    /// <summary>BoostOutput reported by the game.</summary>
    public double? BoostOutput { get; init; }
    /// <summary>BoostReserve reported by the game.</summary>
    public double? BoostReserve { get; init; }
    /// <summary>Shields reported by the game.</summary>
    public double? Shields { get; init; }
    /// <summary>Hull reported by the game.</summary>
    public double? Hull { get; init; }
    /// <summary>Fuel reported by the game.</summary>
    public double? Fuel { get; init; }
    /// <summary>QuantumFuel reported by the game.</summary>
    public double? QuantumFuel { get; init; }
    /// <summary>Fps reported by the game.</summary>
    public double? Fps { get; init; }
    /// <summary>CrimeStat reported by the game.</summary>
    public int? CrimeStat { get; init; }
    /// <summary>Completed reported by the game.</summary>
    public int? Completed { get; init; }
    /// <summary>Total reported by the game.</summary>
    public int? Total { get; init; }
    /// <summary>SecondsLeft reported by the game.</summary>
    public int? SecondsLeft { get; init; }
    /// <summary>Gear reported by the game.</summary>
    public bool? Gear { get; init; }
    /// <summary>Lights reported by the game.</summary>
    public bool? Lights { get; init; }
    /// <summary>Vtol reported by the game.</summary>
    public bool? Vtol { get; init; }
    /// <summary>Doors reported by the game.</summary>
    public bool? Doors { get; init; }
    /// <summary>Hit reported by the game.</summary>
    public bool? Hit { get; init; }
    /// <summary>Proximity reported by the game.</summary>
    public bool? Proximity { get; init; }
    /// <summary>Missile reported by the game.</summary>
    public bool? Missile { get; init; }
    /// <summary>United Earth Credits balance. Null while the game sends no player state.</summary>
    public long? Uec { get; init; }
    /// <summary>On foot, EVA or Seated. Empty when unknown.</summary>
    public string Locomotion { get; init; } = string.Empty;
    /// <summary>Pilot, Gunner or Crew while seated. Empty otherwise.</summary>
    public string CrewRole { get; init; } = string.Empty;
    /// <summary>Name of the occupied seat while seated.</summary>
    public string Seat { get; init; } = string.Empty;
    /// <summary>Law jurisdiction the player is in, as the HUD names it. Empty outside any jurisdiction.</summary>
    public string Jurisdiction { get; init; } = string.Empty;
    /// <summary>True inside an armistice zone. Null when the location is unknown.</summary>
    public bool? Armistice { get; init; }
    /// <summary>Health as a percentage of the maximum.</summary>
    public double? Health { get; init; }
    /// <summary>Blood oxygen saturation as a percentage of the maximum.</summary>
    public double? Oxygen { get; init; }
    /// <summary>Food level as a percentage. It falls over time and recovers by eating, so low is bad.</summary>
    public double? Hunger { get; init; }
    /// <summary>Hydration as a percentage. It falls over time and recovers by drinking, so low is bad.</summary>
    public double? Thirst { get; init; }
    /// <summary>Core body temperature in degrees Celsius.</summary>
    public double? BodyTemperature { get; init; }
    /// <summary>Heart rate in beats per minute. Null when the game reports none.</summary>
    public double? HeartRate { get; init; }
    /// <summary>Drug intoxication: 0 sober, 1 mild, 2 intoxicated, 3 overdosed.</summary>
    public int? Intoxication { get; init; }
    /// <summary>Local gravity in G. Zero in space is a real reading.</summary>
    public double? Gravity { get; init; }
    /// <summary>Surrounding atmospheric pressure in atmospheres. Zero in vacuum is a real reading.</summary>
    public double? Pressure { get; init; }
    /// <summary>Apparent temperature outside the suit in degrees Celsius.</summary>
    public double? OutsideTemperature { get; init; }
    /// <summary>Environmental radiation exposure rate at the player's position, in the game's units.</summary>
    public double? Radiation { get; init; }
    /// <summary>True when the surrounding air is safe to breathe without a helmet.</summary>
    public bool? Breathable { get; init; }
    /// <summary>Power plant reactors switched on. Null when the ship reports no power state.</summary>
    public bool? PowerPlants { get; init; }
    /// <summary>Main engines switched on. Null when the ship reports no power state.</summary>
    public bool? PowerEngines { get; init; }
    /// <summary>Weapon systems switched on. Null when the ship reports no power state.</summary>
    public bool? PowerWeapons { get; init; }
    /// <summary>Cooling systems switched on. Null when the ship reports no power state.</summary>
    public bool? PowerCoolers { get; init; }
    /// <summary>Life support switched on. Null when the ship reports no power state.</summary>
    public bool? PowerLifeSupport { get; init; }
    /// <summary>Gravity generators switched on. Null when the ship reports no power state.</summary>
    public bool? PowerGravity { get; init; }
    /// <summary>Radar and sensor arrays switched on. Null when the ship reports no power state.</summary>
    public bool? PowerSensors { get; init; }
    /// <summary>Shield generators switched on. Null when the ship reports no power state.</summary>
    public bool? PowerShieldGenerators { get; init; }
    /// <summary>Shield emitters switched on. Null when the ship reports no power state.</summary>
    public bool? PowerShieldEmitters { get; init; }
    /// <summary>Warning lamp for the power system: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string PowerLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the weapon system: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string WeaponsLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the thruster system: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string ThrustersLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the shield system: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string ShieldsLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the cooling system: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string CoolingLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the quantum drive: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string QuantumLamp { get; init; } = string.Empty;
    /// <summary>Warning lamp for the radar and sensors: "ok", "off", "minor", "major", or empty when unknown.</summary>
    public string RadarLamp { get; init; } = string.Empty;
    /// <summary>Actions available for this session.</summary>
    public string[] Actions { get; init; } = [];
}