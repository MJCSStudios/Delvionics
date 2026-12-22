using Google.Protobuf;
using Grpc.Core;
using MJCS.Delvionics.Core;
using MJCS.Delvionics.Game;
using Sc.Game.Telemetry.V1;
using System.Buffers.Binary;
using System.Net;
using Lamp = Sc.Game.Telemetry.V1.VehicleAnnunciator.Types.AnnunciatorState;

namespace MJCS.Delvionics.Tests;

/// <summary>Exercise the generated gRPC wire client and the projection without a game, passphrase or open ports.</summary>
public sealed class GameTests
{
    private static TelemetryStreamResponse Sample() => new()
    {
        Header = new FrameHeader { GameTimeUnixMs = 1000 },
        Game = new GameFrame { State = GameState.InGame }
    };

    /// <summary>Malformed secrets must fail before a channel sends any metadata.</summary>
    [Theory]
    [InlineData("  ")]
    [InlineData("left\rright")]
    [InlineData("left\nright")]
    [InlineData("π")]
    public void RejectsInvalidPassphrases(string phrase)
    {
        Assert.Throws<ArgumentException>(() => new GameClient(phrase));
        Assert.Throws<ArgumentException>(() => new GameClient(new string('x', 129)));
    }

    /// <summary>Map the complete dashboard, including zero-valued optional measurements.</summary>
    [Fact]
    public void MapsShipAndActor()
    {
        TelemetryStreamResponse frame = Sample();
        frame.Game.Debug = new GameDebugInfo { Fps = 72 };
        frame.Actor = new ActorFrame
        {
            State = new ActorState
            {
                PlayerName = "Test", CrimeStat = 2, OperatorMode = ActorOperatorMode.Mining,
                UecBalance = 1234567, Locomotion = ActorLocomotionState.Seated, CrewRole = ActorCrewRole.Pilot, SeatName = "Pilot seat",
                Location = new ActorLocation
                {
                    Hierarchy = { new LocationName { Id = "Stanton" }, new LocationName { DisplayName = "Daymar" } },
                    Jurisdiction = new LocationName { DisplayName = "Crusader Industries" },
                    ArmisticeZone = true
                }
            },
            Vitals = new ActorVitals
            {
                Health = new Gauge { Current = 75, Max = 100 },
                Oxygen = new Gauge { Current = 0.98f, Max = 1 },
                Hunger = new Gauge { Current = 20, Max = 80 },
                Thirst = new Gauge { Current = 0, Max = 100 },
                BodyTemperature = new Gauge { Current = 36.6f, Max = 45 },
                HeartRate = 82, Gravity = 0.32f, Pressure = 0, IntoxicationLevel = 1
            },
            Environment = new ActorEnvironment { ExternalTemperature = -42.5f, AmbientRadiationRate = 0.25f, BreathableAtmosphere = false }
        };
        frame.Vehicle = new VehicleFrame
        {
            State = new VehicleState
            {
                Name = "Titan", Health = 0, LightsEnabled = true,
                Shields = new VehicleShields { Level = 0.7f },
                Doors = new VehicleDoorState { OpenState = VehicleDoorState.Types.DoorOpenState.Closed },
                MasterMode = new VehicleMasterModeState { Mode = VehicleMasterMode.Scm },
                QuantumTravel = new VehicleQuantumTravel { State = QuantumTravelState.Aligning },
                Annunciators = new VehicleAnnunciator
                {
                    Hit = Lamp.MinorFlashing, Prox = Lamp.Nominal, Misl = Lamp.MajorOn,
                    Pwr = Lamp.Nominal, Wpn = Lamp.Off, Thr = Lamp.MinorOn, Shld = Lamp.MajorFlashing
                },
                Power = new VehiclePowerState { Powerplants = true, Engines = true, Weapons = false, ShieldGenerators = true },
                Flight = new VehicleFlight
                {
                    State = new VehicleFlightState
                    {
                        Gear = VehicleComponentDeploymentState.Deployed,
                        Vtol = VehicleComponentDeploymentState.Retracted
                    },
                    Instruments = new VehicleFlightInstruments
                    {
                        Heading = 235, Speed = 450, Altitude = 0, RadarAltitude = 99,
                        VerticalSpeedIndicator = -5, AtmosphericDensity = 0.5f,
                        HydrogenFuel = 0.65f, QuantumFuel = 0.32f,
                        Boost = new VehicleThrusterBoost { Engaged = true, Output = 0.2f, Reserves = 0.8f }
                    }
                }
            }
        };

        DeckState state = new TelemetryMapper().Map(frame, []);
        Assert.True(state.Connected);
        Assert.Equal("In game", state.GameState);
        Assert.Equal(72, state.Fps);
        Assert.Equal("Test", state.Pilot);
        Assert.Equal(2, state.CrimeStat);
        Assert.Equal("Stanton / Daymar", state.Location);
        Assert.Equal("Titan", state.Ship);
        Assert.Equal("SCM", state.MasterMode);
        Assert.Equal("Mining", state.OperatorMode);
        Assert.Equal("Aligning", state.QuantumState);
        Assert.True(state.Gear);
        Assert.False(state.Vtol);
        Assert.True(state.Lights);
        Assert.False(state.Doors);
        Assert.True(state.Hit);
        Assert.False(state.Proximity);
        Assert.True(state.Missile);
        Assert.Equal(235, state.Heading);
        Assert.Equal(450, state.Speed);
        Assert.Equal(0, state.Altitude);
        Assert.Equal(99, state.RadarAltitude);
        Assert.Equal(-5, state.VerticalSpeed);
        Assert.Equal(0.5, state.Density);
        Assert.Equal(65, state.Fuel);
        Assert.Equal(32, state.QuantumFuel);
        Assert.Equal(0, state.Hull);
        Assert.Equal(70, state.Shields);
        Assert.Equal(20, state.BoostOutput);
        Assert.Equal(80, state.BoostReserve);
        Assert.True(state.PowerPlants);
        Assert.True(state.PowerEngines);
        Assert.False(state.PowerWeapons);
        Assert.False(state.PowerCoolers);
        Assert.True(state.PowerShieldGenerators);
        Assert.Equal("ok", state.PowerLamp);
        Assert.Equal("off", state.WeaponsLamp);
        Assert.Equal("minor", state.ThrustersLamp);
        Assert.Equal("major", state.ShieldsLamp);
        Assert.Equal(string.Empty, state.CoolingLamp);
        Assert.Equal(1234567, state.Uec);
        Assert.Equal("Seated", state.Locomotion);
        Assert.Equal("Pilot", state.CrewRole);
        Assert.Equal("Pilot seat", state.Seat);
        Assert.Equal("Crusader Industries", state.Jurisdiction);
        Assert.True(state.Armistice);
        Assert.Equal(75, state.Health);
        Assert.Equal(98, state.Oxygen!.Value, 3);
        Assert.Equal(25, state.Hunger);
        Assert.Equal(0, state.Thirst);
        Assert.Equal(36.6, state.BodyTemperature!.Value, 3);
        Assert.Equal(82, state.HeartRate);
        Assert.Equal(1, state.Intoxication);
        Assert.Equal(0.32, state.Gravity!.Value, 3);
        Assert.Equal(0, state.Pressure);
        Assert.Equal(-42.5, state.OutsideTemperature);
        Assert.Equal(0.25, state.Radiation);
        Assert.False(state.Breathable);
    }

    /// <summary>Radar sentinel and invalid distances are unavailable; real distances, including zero, survive.</summary>
    [Theory]
    [InlineData(float.MaxValue, null)]
    [InlineData(float.MinValue, null)]
    [InlineData(float.NaN, null)]
    [InlineData(float.PositiveInfinity, null)]
    [InlineData(float.NegativeInfinity, null)]
    [InlineData(-1f, null)]
    [InlineData(0f, 0d)]
    [InlineData(99.5f, 99.5d)]
    [InlineData(1000000f, 1000000d)]
    public void MapsRadarAltitude(float reading, double? expected)
    {
        TelemetryStreamResponse frame = Sample();
        frame.Vehicle = new VehicleFrame
        {
            State = new VehicleState
            {
                Flight = new VehicleFlight
                {
                    Instruments = new VehicleFlightInstruments { RadarAltitude = reading }
                }
            }
        };

        TelemetryMapper mapper = new();
        Assert.Null(mapper.Map(Sample(), []).RadarAltitude);
        Assert.Equal(expected, mapper.Map(frame, []).RadarAltitude);
        frame.Vehicle.State.Flight.Instruments.RadarAltitude = 42;
        Assert.Equal(42, mapper.Map(frame, []).RadarAltitude);
    }

    /// <summary>Without a player frame every player reading is unknown. Broken gauges never become a false zero.</summary>
    [Fact]
    public void PlayerReadingsMissingOrInvalid()
    {
        TelemetryMapper mapper = new();
        DeckState none = mapper.Map(Sample(), []);
        Assert.Null(none.Uec);
        Assert.Null(none.Health);
        Assert.Null(none.HeartRate);
        Assert.Null(none.Gravity);
        Assert.Null(none.Breathable);
        Assert.Null(none.Armistice);
        Assert.Equal(string.Empty, none.Locomotion);
        Assert.Equal(string.Empty, none.Jurisdiction);

        TelemetryStreamResponse frame = Sample();
        frame.Actor = new ActorFrame
        {
            State = new ActorState(),
            Vitals = new ActorVitals
            {
                Health = new Gauge { Current = 50, Max = 0 },
                Oxygen = new Gauge { Current = float.NaN, Max = 1 },
                Hunger = new Gauge { Current = 150, Max = 100 },
                HeartRate = 0, Gravity = -1, Pressure = float.PositiveInfinity, IntoxicationLevel = 9
            }
        };
        DeckState state = mapper.Map(frame, []);
        Assert.Equal(0, state.Uec);
        Assert.Null(state.Health);
        Assert.Null(state.Oxygen);
        Assert.Equal(100, state.Hunger);
        Assert.Null(state.Thirst);
        Assert.Null(state.BodyTemperature);
        Assert.Null(state.HeartRate);
        Assert.Null(state.Gravity);
        Assert.Null(state.Pressure);
        Assert.Null(state.Intoxication);
        Assert.Null(state.OutsideTemperature);
        Assert.Null(state.Breathable);
        Assert.False(state.Armistice.HasValue);
    }

    /// <summary>Distinguish missing telemetry from real zeroes and reject incomplete envelopes.</summary>
    [Fact]
    public void HandlesMissingUnknownAndInvalidMeasurements()
    {
        TelemetryMapper mapper = new();
        Assert.Throws<InvalidDataException>(() => mapper.Map(new TelemetryStreamResponse(), []));
        TelemetryStreamResponse frame = Sample();
        DeckState empty = mapper.Map(frame, []);
        Assert.Null(empty.Lights);
        Assert.Null(empty.Fps);
        Assert.Null(empty.Hull);
        Assert.Null(empty.Gear);
        Assert.Null(empty.CrimeStat);
        Assert.Null(empty.Fuel);
        Assert.Null(empty.PowerPlants);
        Assert.Null(empty.PowerShieldEmitters);
        Assert.Equal(string.Empty, empty.PowerLamp);
        frame.Vehicle = new VehicleFrame
        {
            State = new VehicleState
            {
                Health = 1.1f, ClassName = "Fallback",
                Flight = new VehicleFlight
                {
                    State = new VehicleFlightState { Gear = VehicleComponentDeploymentState.Deploying },
                    Instruments = new VehicleFlightInstruments
                    {
                        Speed = float.NaN, HydrogenFuel = -1,
                        Boost = new VehicleThrusterBoost { Output = 0.1f, Reserves = float.PositiveInfinity }
                    }
                }
            }
        };
        DeckState state = mapper.Map(frame, []);
        Assert.Equal("Fallback", state.Ship);
        Assert.Equal(100, state.Hull);
        Assert.Equal(0, state.Fuel);
        Assert.Null(state.Speed);
        Assert.Null(state.QuantumFuel);
        Assert.Null(state.Altitude);
        Assert.Null(state.Gear);
        Assert.Null(state.BoostOutput);
        Assert.Null(state.BoostReserve);
    }

    /// <summary>One-time mission details remain valid only while tracking the same revision.</summary>
    [Fact]
    public void PreservesContractAndUsesGameTime()
    {
        TelemetryMapper mapper = new();
        TelemetryStreamResponse frame = Sample();
        ActorContract tracked = new()
        {
            Revision = 1,
            Details = new ContractDetails
            {
                Title = "Freight", EndsAtUnixMs = 2500, ObjectivesCompleted = 1, ObjectivesTotal = 3
            }
        };
        frame.Actor = new ActorFrame { State = new ActorState { TrackedContract = tracked } };
        DeckState initial = mapper.Map(frame, []);
        Assert.Equal("Freight", initial.Mission);
        Assert.Equal(1, initial.Completed);
        Assert.Equal(3, initial.Total);
        Assert.Equal(2, initial.SecondsLeft);
        tracked.Details = null;
        frame.Header.GameTimeUnixMs = 3000;
        DeckState expired = mapper.Map(frame, []);
        Assert.Equal("Freight", expired.Mission);
        Assert.Equal(0, expired.SecondsLeft);
        tracked.Revision++;
        Assert.Empty(mapper.Map(frame, []).Mission);
        tracked.Details = new ContractDetails { Title = "Delivery" };
        Assert.Null(mapper.Map(frame, []).SecondsLeft);
        frame.Actor.State.TrackedContract = null;
        Assert.Empty(mapper.Map(frame, []).Mission);
    }

    /// <summary>Each game result maps to an acknowledgement without replay or raw text disclosure.</summary>
    [Theory]
    [InlineData(TriggerGameActionStatus.Ok)]
    [InlineData(TriggerGameActionStatus.Filtered)]
    [InlineData(TriggerGameActionStatus.MapInactive)]
    [InlineData(TriggerGameActionStatus.RateLimited)]
    [InlineData(TriggerGameActionStatus.HoldNotAllowed)]
    [InlineData(TriggerGameActionStatus.UnknownAction)]
    [InlineData(TriggerGameActionStatus.Failed)]
    [InlineData(TriggerGameActionStatus.Unspecified)]
    public async Task SendsOnlyAnAllowedTap(TriggerGameActionStatus status)
    {
        GamePeer peer = new(status);
        using GameClient client = new("  sample  ", peer);
        Assert.False((await client.TriggerAsync("v_lights", default)).Success);
        await using (IAsyncEnumerator<DeckState> frames = client.StreamAsync(default).GetAsyncEnumerator())
        {
            Assert.True(await frames.MoveNextAsync());
            Assert.Equal("v_lights", Assert.Single(frames.Current.Actions));
            frames.Current.Actions[0] = "other";
            Assert.False((await client.TriggerAsync("other", default)).Success);
            Assert.False((await client.TriggerAsync("V_LIGHTS", default)).Success);
            ActionResult result = await client.TriggerAsync("v_lights", default);
            Assert.Equal(status == TriggerGameActionStatus.Ok, result.Success);
            Assert.DoesNotContain("private", result.Message);
            // The game's reason and status reach the PC window only, never the browser JSON.
            Assert.Contains(status.ToString(), result.Detail);
            Assert.Contains("private", result.Detail);
            Assert.DoesNotContain("private", System.Text.Json.JsonSerializer.Serialize(result, System.Text.Json.JsonSerializerOptions.Web));
            if (status is TriggerGameActionStatus.Failed or TriggerGameActionStatus.Unspecified)
                Assert.NotEqual("Action rejected.", result.Message);
            Assert.False(await frames.MoveNextAsync());
        }
        Assert.False((await client.TriggerAsync("v_lights", default)).Success);
        Assert.Equal(3, peer.Calls);
    }

    /// <summary>Surface credential failures to the PC relay without retrying.</summary>
    [Fact]
    public async Task FailsClosedOnBadAuthentication()
    {
        GamePeer peer = new(TriggerGameActionStatus.Ok) { Unauthorized = true };
        using GameClient client = new("sample", peer);
        await using IAsyncEnumerator<DeckState> stream = client.StreamAsync(default).GetAsyncEnumerator();
        RpcException error = await Assert.ThrowsAsync<RpcException>(() => stream.MoveNextAsync().AsTask());
        Assert.Equal(StatusCode.Unauthenticated, error.StatusCode);
        Assert.False((await client.TriggerAsync("v_lights", default)).Success);
        Assert.Equal(1, peer.Calls);
    }

    /// <summary>Closing an enumerator revokes the catalog, and a new session must fetch it again.</summary>
    [Fact]
    public async Task RejectsConcurrentStreamsAndCancelledActions()
    {
        GamePeer peer = new(TriggerGameActionStatus.Ok);
        using GameClient client = new("sample", peer);
        await using (IAsyncEnumerator<DeckState> first = client.StreamAsync(default).GetAsyncEnumerator())
        {
            Assert.True(await first.MoveNextAsync());
            await using IAsyncEnumerator<DeckState> second = client.StreamAsync(default).GetAsyncEnumerator();
            await Assert.ThrowsAsync<InvalidOperationException>(() => second.MoveNextAsync().AsTask());
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
                client.TriggerAsync("v_lights", new CancellationToken(canceled: true)));
            Assert.Equal(2, peer.Calls);
        }
        Assert.False((await client.TriggerAsync("v_lights", default)).Success);
        await using IAsyncEnumerator<DeckState> replacement = client.StreamAsync(default).GetAsyncEnumerator();
        Assert.True(await replacement.MoveNextAsync());
        Assert.Equal(4, peer.Calls);
    }

    /// <summary>An unavailable game never causes an automatic retry after an uncertain action result.</summary>
    [Fact]
    public async Task FailedTapIsNotReplayed()
    {
        GamePeer peer = new(TriggerGameActionStatus.Ok) { FailAction = true };
        using GameClient client = new("sample", peer);
        await using IAsyncEnumerator<DeckState> frames = client.StreamAsync(default).GetAsyncEnumerator();
        Assert.True(await frames.MoveNextAsync());
        ActionResult result = await client.TriggerAsync("v_lights", default);
        Assert.False(result.Success);
        Assert.Contains("Unavailable", result.Message);
        Assert.Equal(3, peer.Calls);
    }

    // Return real framed protobuf payloads to exercise serialization, paths and metadata.
    /// <summary>Game-supplied reasons are reduced to one short printable line before display.</summary>
    [Fact]
    public void CleansGameReasons()
    {
        Assert.Equal("Seat not ready", GameClient.Clean(" Seat\u0007 not\u202E ready\n"));
        Assert.Equal(200, GameClient.Clean(new string('x', 500)).Length);
        Assert.Equal(string.Empty, GameClient.Clean(null));
    }

    /// <summary>Only newly built frames refresh freshness; each replacement stream accepts its first sequence.</summary>
    [Fact]
    public async Task SkipsResentFramesAndResetsSequenceOnReconnect()
    {
        GamePeer peer = new(TriggerGameActionStatus.Ok) { Sequences = [0, 0, 1, 1, 2, 2] };
        using GameClient client = new("sample", peer);
        for (int session = 0; session < 2; session++)
        {
            int received = 0;
            await foreach (DeckState sample in client.StreamAsync(default))
            {
                Assert.True(sample.Connected);
                received++;
            }
            Assert.Equal(3, received);
            Assert.False((await client.TriggerAsync("v_lights", default)).Success);
        }
    }

    private sealed class GamePeer(TriggerGameActionStatus status) : HttpMessageHandler
    {
        internal int Calls { get; private set; }
        internal ulong[]? Sequences { get; init; }
        internal bool Unauthorized { get; init; }
        internal bool FailAction { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            Calls++;
            Assert.Equal("Bearer sample", request.Headers.Authorization?.ToString());
            Assert.Equal("127.0.0.1", request.RequestUri!.Host);
            Assert.Equal(2942, request.RequestUri.Port);
            Assert.Equal(HttpVersion.Version20, request.Version);
            if (Unauthorized)
                return new HttpResponseMessage(HttpStatusCode.Unauthorized) { Version = HttpVersion.Version20 };

            IMessage message;
            switch (request.RequestUri.AbsolutePath)
            {
                case "/sc.game.telemetry.v1.GameTelemetryService/ListTriggerableActions":
                    message = new ListTriggerableActionsResponse
                    {
                        Actions = { new TriggerableAction { ActionName = "v_lights" } }
                    };
                    break;
                case "/sc.game.telemetry.v1.GameTelemetryService/TelemetryStream":
                    message = Sample();
                    break;
                case "/sc.game.telemetry.v1.GameTelemetryService/TriggerGameAction":
                    byte[] payload = await request.Content!.ReadAsByteArrayAsync(token);
                    TriggerGameActionRequest command = TriggerGameActionRequest.Parser.ParseFrom(payload[5..]);
                    Assert.Equal("v_lights", command.ActionName);
                    Assert.False(command.HasHoldMs);
                    if (FailAction)
                        return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Version = HttpVersion.Version20 };
                    message = new TriggerGameActionResponse { Status = status, Message = "private" };
                    break;
                default:
                    throw new InvalidOperationException("Unexpected RPC.");
            }

            IMessage[] messages = request.RequestUri.AbsolutePath.EndsWith("/TelemetryStream", StringComparison.Ordinal)
                && Sequences is not null
                ? Sequences.Select(sequence => { TelemetryStreamResponse frame = Sample(); frame.Header.Sequence = sequence; return (IMessage)frame; }).ToArray()
                : [message];
            using MemoryStream payloadStream = new();
            foreach (IMessage item in messages)
            {
                byte[] framed = new byte[item.CalculateSize() + 5];
                BinaryPrimitives.WriteInt32BigEndian(framed.AsSpan(1), framed.Length - 5);
                item.WriteTo(framed.AsSpan(5));
                payloadStream.Write(framed);
            }
            byte[] bytes = payloadStream.ToArray();
            HttpResponseMessage response = new(HttpStatusCode.OK)
            {
                Version = HttpVersion.Version20,
                Content = new ByteArrayContent(bytes)
            };
            response.Content.Headers.ContentType = new("application/grpc");
            response.TrailingHeaders.Add("grpc-status", "0");
            return response;
        }
    }
}
