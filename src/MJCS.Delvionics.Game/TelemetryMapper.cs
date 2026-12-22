using MJCS.Delvionics.Core;
using Sc.Game.Telemetry.V1;
using Deployment = Sc.Game.Telemetry.V1.VehicleComponentDeploymentState;
using Door = Sc.Game.Telemetry.V1.VehicleDoorState.Types.DoorOpenState;
using Lamp = Sc.Game.Telemetry.V1.VehicleAnnunciator.Types.AnnunciatorState;

namespace MJCS.Delvionics.Game;

/// <summary>Project one session's protobuf frames into the small, transport-independent dashboard model.</summary>
internal sealed class TelemetryMapper
{
    private uint revision;
    private ContractDetails? contract;

    /// <summary>Map a complete frame, carrying only contract details across frames of the same revision.</summary>
    internal DeckState Map(TelemetryStreamResponse frame, string[] actions)
    {
        if (frame.Header is null || frame.Game is null)
            throw new InvalidDataException("Expected a game frame with a telemetry header.");

        ActorState? actor = frame.Actor?.State;
        ActorVitals? vitals = frame.Actor?.Vitals;
        ActorEnvironment? surroundings = frame.Actor?.Environment;
        VehicleState? ship = frame.Vehicle?.State;
        VehicleFlightInstruments? gauges = ship?.Flight?.Instruments;
        VehicleFlightState? flight = ship?.Flight?.State;
        VehicleAnnunciator? lights = ship?.Annunciators;
        VehiclePowerState? power = ship?.Power;

        // Details are sent just once per revision and can lag the revision announcement.
        // Never display an earlier contract's objectives while waiting for new details.
        ActorContract? tracked = actor?.TrackedContract;
        if (tracked is null || tracked.Revision == 0 || tracked.Revision != revision)
            contract = null;
        revision = tracked?.Revision ?? 0;
        if (revision != 0 && tracked?.Details is not null)
            contract = tracked.Details;

        return new DeckState
        {
            Connected = true,
            Actions = actions,
            GameState = frame.Game.State switch
            {
                GameState.InGame => "In game",
                GameState.FrontEnd => "Front end",
                GameState.Loading => "Loading",
                _ => string.Empty
            },
            Fps = Finite(frame.Game.Debug?.Fps),
            Ship = string.IsNullOrWhiteSpace(ship?.Name) ? ship?.ClassName ?? string.Empty : ship.Name,
            Pilot = actor?.PlayerName ?? string.Empty,
            CrimeStat = Count(actor?.CrimeStat),
            Uec = actor?.UecBalance,
            Locomotion = actor?.Locomotion switch
            {
                ActorLocomotionState.OnFoot => "On foot",
                ActorLocomotionState.Eva => "EVA",
                ActorLocomotionState.Seated => "Seated",
                _ => string.Empty
            },
            CrewRole = actor?.CrewRole switch
            {
                ActorCrewRole.Pilot => "Pilot",
                ActorCrewRole.Gunner => "Gunner",
                ActorCrewRole.Crew => "Crew",
                _ => string.Empty
            },
            Seat = actor?.SeatName ?? string.Empty,
            Jurisdiction = Name(actor?.Location?.Jurisdiction),
            Armistice = actor?.Location?.ArmisticeZone,
            Health = Ratio(vitals?.Health),
            Oxygen = Ratio(vitals?.Oxygen),
            Hunger = Ratio(vitals?.Hunger),
            Thirst = Ratio(vitals?.Thirst),
            BodyTemperature = Finite(vitals?.BodyTemperature?.Current),
            // A living character always has a pulse. Zero means the game is not reporting one.
            HeartRate = Finite(vitals?.HeartRate) is double pulse && pulse > 0 ? pulse : null,
            Intoxication = vitals?.IntoxicationLevel is int level and >= 0 and <= 3 ? level : null,
            Gravity = Finite(vitals?.Gravity) is double g && g >= 0 ? g : null,
            Pressure = Finite(vitals?.Pressure) is double atm && atm >= 0 ? atm : null,
            OutsideTemperature = Finite(surroundings?.ExternalTemperature),
            Radiation = Finite(surroundings?.AmbientRadiationRate) is double rate && rate >= 0 ? rate : null,
            Breathable = surroundings?.BreathableAtmosphere,
            Mission = contract?.Title ?? string.Empty,
            Completed = Count(contract?.ObjectivesCompleted),
            Total = Count(contract?.ObjectivesTotal),
            SecondsLeft = contract?.HasEndsAtUnixMs == true && frame.Header.GameTimeUnixMs > 0
                ? (int)Math.Clamp(Math.Ceiling(((double)contract.EndsAtUnixMs - frame.Header.GameTimeUnixMs) / 1000), 0, int.MaxValue)
                : null,
            Location = actor?.Location is ActorLocation location
                ? string.Join(" / ", location.Hierarchy.Select(Name).Where(name => name.Length > 0))
                : string.Empty,
            MasterMode = ship?.MasterMode?.Mode switch
            {
                VehicleMasterMode.Navigation => "NAV",
                VehicleMasterMode.Scm => "SCM",
                VehicleMasterMode.Stealth => "Stealth",
                _ => string.Empty
            },
            OperatorMode = actor?.OperatorMode switch
            {
                ActorOperatorMode.QuantumNavigation => "Quantum nav",
                ActorOperatorMode mode when mode != ActorOperatorMode.Unspecified && Enum.IsDefined(mode) => mode.ToString(),
                _ => string.Empty
            },
            QuantumState = ship?.QuantumTravel?.State is QuantumTravelState state &&
                state != QuantumTravelState.Unspecified && Enum.IsDefined(state) ? state.ToString() : string.Empty,
            Heading = Finite(gauges?.Heading),
            Speed = Finite(gauges?.Speed),
            Altitude = gauges?.HasAltitude == true ? Finite(gauges.Altitude) : null,
            RadarAltitude = RadarDistance(gauges?.RadarAltitude),
            VerticalSpeed = Finite(gauges?.VerticalSpeedIndicator),
            Density = Finite(gauges?.AtmosphericDensity),
            BoostOutput = gauges?.Boost?.Engaged == true ? Percent(gauges.Boost.Output) : null,
            BoostReserve = Percent(gauges?.Boost?.Reserves),
            Shields = Percent(ship?.Shields?.Level),
            Hull = ship?.HasHealth == true ? Percent(ship.Health) : null,
            Fuel = Percent(gauges?.HydrogenFuel),
            QuantumFuel = gauges?.HasQuantumFuel == true ? Percent(gauges.QuantumFuel) : null,
            Gear = Deployed(flight?.Gear),
            Vtol = Deployed(flight?.Vtol),
            Lights = ship?.LightsEnabled,
            Doors = ship?.Doors?.OpenState switch { Door.Opened => true, Door.Closed => false, _ => null },
            Hit = Warning(lights?.Hit),
            Proximity = Warning(lights?.Prox),
            Missile = Warning(lights?.Misl),
            // Only on/off per system group is reported. The game sends no power level or distribution.
            PowerPlants = power?.Powerplants,
            PowerEngines = power?.Engines,
            PowerWeapons = power?.Weapons,
            PowerCoolers = power?.Coolers,
            PowerLifeSupport = power?.LifeSupport,
            PowerGravity = power?.GravityGenerators,
            PowerSensors = power?.Sensors,
            PowerShieldGenerators = power?.ShieldGenerators,
            PowerShieldEmitters = power?.ShieldEmitters,
            PowerLamp = Panel(lights?.Pwr),
            WeaponsLamp = Panel(lights?.Wpn),
            ThrustersLamp = Panel(lights?.Thr),
            ShieldsLamp = Panel(lights?.Shld),
            CoolingLamp = Panel(lights?.Cool),
            QuantumLamp = Panel(lights?.Qdrv),
            RadarLamp = Panel(lights?.Radr)
        };
    }

    // Preserve a missing reading instead of turning it into a false critical condition.
    private static double? Finite(float? value) => value is float number && float.IsFinite(number) ? number : null;

    // The game can report float.MaxValue when radar has no surface distance.
    // It is finite, but must remain an unavailable reading in the dashboard.
    private static double? RadarDistance(float? value) =>
        value is float number && float.IsFinite(number) && number >= 0 && number < float.MaxValue ? number : null;

    private static double? Percent(float? ratio) =>
        Finite(ratio) is double number ? Math.Round(Math.Clamp(number, 0, 1) * 100, 3) : null;
    private static string Name(LocationName? place) =>
        place is null ? string.Empty : string.IsNullOrWhiteSpace(place.DisplayName) ? place.Id ?? string.Empty : place.DisplayName;

    // Gauges carry their own maximum. A missing or non-positive maximum cannot be shown as a percentage.
    private static double? Ratio(Gauge? gauge) =>
        gauge is not null && Finite(gauge.Max) is double max && max > 0 && Finite(gauge.Current) is double current
            ? Percent((float)(current / max))
            : null;

    private static int? Count(uint? value) => value is <= int.MaxValue ? (int)value.Value : null;

    private static bool? Deployed(Deployment? state) => state switch
    {
        Deployment.Deployed => true,
        Deployment.Retracted => false,
        _ => null
    };

    // Subsystem lamps keep "off" separate from "ok", because a powered-down system is not a fault.
    private static string Panel(Lamp? state) => state switch
    {
        Lamp.Nominal => "ok",
        Lamp.Off => "off",
        Lamp.MinorFlashing or Lamp.MinorOn => "minor",
        Lamp.MajorFlashing or Lamp.MajorOn => "major",
        _ => string.Empty
    };

    private static bool? Warning(Lamp? state) => state switch
    {
        Lamp.MinorFlashing or Lamp.MinorOn or Lamp.MajorFlashing or Lamp.MajorOn => true,
        Lamp.Off or Lamp.Nominal => false,
        _ => null
    };
}
