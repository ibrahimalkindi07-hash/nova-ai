using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Nova.Core;
using Nova.Core.Agent;
using Nova.Utilities;

namespace Nova.Orchestrator.Agent.Tools
{
    public sealed class HomeSenseTool : AgentToolBase
    {
        private readonly IHomeSenseManager _homeSense;

        public HomeSenseTool(IHomeSenseManager homeSense)
            : base("home_sense", "Query Nova's Home Sense system for occupancy, environmental data, and device status. Parameters: action (string: 'discover', 'occupancy', 'environment', 'devices', 'room_occupancy'), room (string, optional).", ToolCategory.SystemInfo, timeoutMs: 30_000)
        {
            _homeSense = homeSense;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action'. Use: discover, occupancy, environment, devices, room_occupancy");

            try
            {
                return action switch
                {
                    "discover" => await ExecuteDiscoverAsync(ct),
                    "occupancy" => await ExecuteAllOccupancyAsync(ct),
                    "environment" => await ExecuteAllEnvironmentAsync(ct),
                    "devices" => await ExecuteDevicesAsync(ct),
                    "room_occupancy" => await ExecuteRoomOccupancyAsync(p, ct),
                    "room_environment" => await ExecuteRoomEnvironmentAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: discover, occupancy, environment, devices, room_occupancy, room_environment")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "home_sense tool");
                return ToolResult.Failure($"Home Sense operation failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteDiscoverAsync(CancellationToken ct)
        {
            var devices = await _homeSense.DiscoverAllAsync(ct);

            if (devices.Count == 0)
                return ToolResult.Ok("No Home Sense devices discovered. Make sure provider is configured.");

            var lines = devices.Select(d => $"  {d.Name} ({d.Type}) - {d.Location} - {(d.IsOnline ? "Online" : "Offline")}").ToList();
            return ToolResult.Ok($"Discovered {devices.Count} device(s):", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteDevicesAsync(CancellationToken ct)
        {
            var devices = _homeSense.AllDevices;

            if (devices.Count == 0)
                return ToolResult.Ok("No registered devices.");

            var lines = devices.Select(d => $"  {d.Name} [{d.Type}] - {d.Location} - {(d.IsOnline ? "Online" : "Offline")} - Last seen: {d.LastSeen:yyyy-MM-dd HH:mm:ss}").ToList();
            return ToolResult.Ok($"Registered devices ({devices.Count}):", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteAllOccupancyAsync(CancellationToken ct)
        {
            var occupancy = await _homeSense.GetAllOccupancyAsync(ct);

            if (occupancy.Count == 0)
                return ToolResult.Ok("No occupancy data available.");

            var lines = occupancy.Select(o => $"  {o.RoomName}: {o.OccupantCount} occupant(s) (confidence: {o.Confidence:P0})").ToList();
            return ToolResult.Ok($"Occupancy for {occupancy.Count} room(s):", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteRoomOccupancyAsync(ToolParameters p, CancellationToken ct)
        {
            var room = p.GetString("room");
            if (string.IsNullOrWhiteSpace(room))
                return ToolResult.Failure("Missing 'room' parameter for room_occupancy.");

            var occupancy = await _homeSense.GetRoomOccupancyAsync(room, ct);

            if (occupancy == null)
                return ToolResult.Failure($"No occupancy data for room '{room}'.");

            return ToolResult.Ok($"{occupancy.RoomName}: {occupancy.OccupantCount} occupant(s) (confidence: {occupancy.Confidence:P0})", $"Timestamp: {occupancy.Timestamp:yyyy-MM-dd HH:mm:ss}");
        }

        private async Task<ToolResult> ExecuteAllEnvironmentAsync(CancellationToken ct)
        {
            var devices = _homeSense.AllDevices.Where(d => d.IsOnline).ToList();
            var readings = new List<EnvironmentalReading>();

            foreach (var device in devices)
            {
                try
                {
                    var reading = await _homeSense.GetRoomEnvironmentAsync(device.Location, ct);
                    if (reading != null) readings.Add(reading);
                }
                catch { }
            }

            if (readings.Count == 0)
                return ToolResult.Ok("No environmental data available.");

            var lines = readings.Select(r => $"  {r.RoomId}: {r.TemperatureC:0.1}°C, {r.HumidityPercent:0}% RH, CO2: {r.CO2Ppm:0} ppm").ToList();
            return ToolResult.Ok($"Environmental data for {readings.Count} room(s):", string.Join("\n", lines));
        }

        private async Task<ToolResult> ExecuteRoomEnvironmentAsync(ToolParameters p, CancellationToken ct)
        {
            var room = p.GetString("room");
            if (string.IsNullOrWhiteSpace(room))
                return ToolResult.Failure("Missing 'room' parameter for room_environment.");

            var reading = await _homeSense.GetRoomEnvironmentAsync(room, ct);

            if (reading == null)
                return ToolResult.Failure($"No environmental data for room '{room}'.");

            var lines = new List<string>
            {
                $"Room: {reading.RoomId}",
                $"Temperature: {reading.TemperatureC:0.1}°C",
                $"Humidity: {reading.HumidityPercent:0}%",
                $"Pressure: {reading.PressureHPa:0} hPa",
                $"CO2: {reading.CO2Ppm:0} ppm",
                $"VOC Index: {reading.VOCIndex:0}"
            };

            return ToolResult.Ok($"Environmental data for {room}:", string.Join("\n", lines));
        }
    }
}