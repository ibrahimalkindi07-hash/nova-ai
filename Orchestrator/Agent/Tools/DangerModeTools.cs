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
    public sealed class DangerModeTool : AgentToolBase
    {
        private readonly IDangerMode _dangerMode;

        public DangerModeTool(IDangerMode dangerMode)
            : base("danger_mode", "Control Nova's defensive Danger Mode. Parameters: action (string: 'status', 'enable', 'disable', 'lockdown', 'exit_lockdown', 'scan'), reason (string, required for enable/lockdown).", ToolCategory.SystemInfo, requiresConfirmation: true, timeoutMs: 60_000)
        {
            _dangerMode = dangerMode;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action' parameter. Use: status, enable, disable, lockdown, exit_lockdown, scan");

            try
            {
                return action switch
                {
                    "status" => await ExecuteStatusAsync(ct),
                    "enable" => await ExecuteEnableAsync(p, ct),
                    "disable" => await ExecuteDisableAsync(p, ct),
                    "lockdown" => await ExecuteLockdownAsync(p, ct),
                    "exit_lockdown" => await ExecuteExitLockdownAsync(ct),
                    "scan" => await ExecuteScanAsync(ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: status, enable, disable, lockdown, exit_lockdown, scan")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "danger_mode tool");
                return ToolResult.Failure($"Danger Mode operation failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteStatusAsync(CancellationToken ct)
        {
            var status = await _dangerMode.GetStatusAsync(ct);

            var lines = new List<string>
            {
                $"Danger Mode State: {status.State}",
                status.ActivatedAt.HasValue ? $"Activated: {status.ActivatedAt.Value:yyyy-MM-dd HH:mm:ss} UTC" : "Not activated",
                !string.IsNullOrWhiteSpace(status.ActivatedBy) ? $"Reason: {status.ActivatedBy}" : "",
                "",
                "Active Restrictions:"
            };

            if (status.ActiveRestrictions.Count > 0)
                lines.AddRange(status.ActiveRestrictions.Select(r => $"  - {r}"));
            else
                lines.Add("  None");

            if (status.ProcessThreats.Count > 0)
            {
                lines.Add("");
                lines.Add($"Process Threats ({status.ProcessThreats.Count}):");
                lines.AddRange(status.ProcessThreats.Take(10).Select(t => $"  [{t.ThreatLevel}] PID {t.ProcessId} - {t.ProcessName} ({string.Join(", ", t.Indicators)})"));
            }

            if (status.NetworkThreats.Count > 0)
            {
                lines.Add("");
                lines.Add($"Network Threats ({status.NetworkThreats.Count}):");
                lines.AddRange(status.NetworkThreats.Take(10).Select(t => $"  [{t.ThreatLevel}] {t.RemoteAddress}:{t.RemotePort} <- {t.LocalProcessName} (PID {t.LocalProcessId})"));
            }

            return ToolResult.Ok($"Danger Mode: {status.State}", string.Join("\n", lines.Where(l => !string.IsNullOrWhiteSpace(l))));
        }

        private async Task<ToolResult> ExecuteEnableAsync(ToolParameters p, CancellationToken ct)
        {
            var reason = p.GetString("reason");
            if (string.IsNullOrWhiteSpace(reason))
                return ToolResult.Failure("Missing 'reason' for enabling Danger Mode.");

            var ok = await _dangerMode.EnableAsync(reason, ct);
            return ok
                ? ToolResult.Ok($"Danger Mode enabled: {reason}")
                : ToolResult.Failure("Danger Mode is already enabled or could not be activated.");
        }

        private async Task<ToolResult> ExecuteDisableAsync(ToolParameters p, CancellationToken ct)
        {
            var reason = p.GetString("reason", "Manual disable");
            var ok = await _dangerMode.DisableAsync(reason, ct);
            return ok
                ? ToolResult.Ok($"Danger Mode disabled: {reason}")
                : ToolResult.Failure("Danger Mode is already disabled.");
        }

        private async Task<ToolResult> ExecuteLockdownAsync(ToolParameters p, CancellationToken ct)
        {
            var reason = p.GetString("reason");
            if (string.IsNullOrWhiteSpace(reason))
                return ToolResult.Failure("Missing 'reason' for lockdown.");

            var ok = await _dangerMode.EnterLockdownAsync(reason, ct);
            return ok
                ? ToolResult.Ok($"LOCKDOWN ACTIVATED: {reason}")
                : ToolResult.Failure("Already in lockdown or could not activate.");
        }

        private async Task<ToolResult> ExecuteExitLockdownAsync(CancellationToken ct)
        {
            var ok = await _dangerMode.ExitLockdownAsync(ct);
            return ok
                ? ToolResult.Ok("Lockdown exited. Danger Mode remains enabled.")
                : ToolResult.Failure("Not in lockdown.");
        }

        private async Task<ToolResult> ExecuteScanAsync(CancellationToken ct)
        {
            var result = await _dangerMode.RunSecurityScanAsync(ct);

            var lines = new List<string>
            {
                $"Security Scan Complete - {result.ScannedAt:yyyy-MM-dd HH:mm:ss}",
                $"Processes Scanned: {result.ProcessesScanned}",
                $"Network Connections Scanned: {result.NetworkConnectionsScanned}",
                $"Overall Threat Level: {result.OverallThreatLevel}",
                "",
                $"Process Threats: {result.ProcessThreats.Count}"
            };

            if (result.ProcessThreats.Count > 0)
            {
                lines.AddRange(result.ProcessThreats.Take(10).Select(t => $"  [{t.ThreatLevel}] PID {t.ProcessId} - {t.ProcessName} ({string.Join(", ", t.Indicators)})"));
            }

            lines.Add("");
            lines.Add($"Network Threats: {result.NetworkThreats.Count}");

            if (result.NetworkThreats.Count > 0)
            {
                lines.AddRange(result.NetworkThreats.Take(10).Select(t => $"  [{t.ThreatLevel}] {t.RemoteAddress}:{t.RemotePort} <- {t.LocalProcessName} (PID {t.LocalProcessId})"));
            }

            if (result.Recommendations.Count > 0)
            {
                lines.Add("");
                lines.Add("Recommendations:");
                lines.AddRange(result.Recommendations.Select(r => $"  - {r}"));
            }

            return ToolResult.Ok($"Scan complete. Threat level: {result.OverallThreatLevel}", string.Join("\n", lines));
        }
    }

    public sealed class CredentialVaultTool : AgentToolBase
    {
        private readonly ICredentialVault _vault;

        public CredentialVaultTool(ICredentialVault vault)
            : base("credential_vault", "Manage Nova's encrypted credential vault. Parameters: action (string: 'store', 'retrieve', 'delete', 'list', 'lock', 'unlock'), key (string), value (string, for store), master_password (string, for unlock).", ToolCategory.SystemInfo, requiresConfirmation: true, timeoutMs: 10_000)
        {
            _vault = vault;
        }

        protected override async Task<ToolResult> ExecuteCoreAsync(ToolParameters p, CancellationToken ct)
        {
            var action = p.GetString("action")?.ToLowerInvariant();
            if (string.IsNullOrWhiteSpace(action))
                return ToolResult.Failure("Missing 'action'. Use: store, retrieve, delete, list, lock, unlock");

            try
            {
                return action switch
                {
                    "store" => await ExecuteStoreAsync(p, ct),
                    "retrieve" => await ExecuteRetrieveAsync(p, ct),
                    "delete" => await ExecuteDeleteAsync(p, ct),
                    "list" => await ExecuteListAsync(ct),
                    "lock" => await ExecuteLockAsync(ct),
                    "unlock" => await ExecuteUnlockAsync(p, ct),
                    _ => ToolResult.Failure($"Unknown action '{action}'. Use: store, retrieve, delete, list, lock, unlock")
                };
            }
            catch (Exception ex)
            {
                ErrorHandler.Handle(ex, "credential_vault tool");
                return ToolResult.Failure($"Credential vault operation failed: {ex.Message}");
            }
        }

        private async Task<ToolResult> ExecuteStoreAsync(ToolParameters p, CancellationToken ct)
        {
            var key = p.GetString("key");
            var value = p.GetString("value");
            if (string.IsNullOrWhiteSpace(key) || value == null)
                return ToolResult.Failure("Missing 'key' or 'value'.");

            var ok = await _vault.StoreAsync(key, value, ct);
            return ok
                ? ToolResult.Ok($"Stored credential: {key}")
                : ToolResult.Failure("Vault is locked. Unlock first.");
        }

        private async Task<ToolResult> ExecuteRetrieveAsync(ToolParameters p, CancellationToken ct)
        {
            var key = p.GetString("key");
            if (string.IsNullOrWhiteSpace(key))
                return ToolResult.Failure("Missing 'key'.");

            var value = await _vault.RetrieveAsync(key, ct);
            return value != null
                ? ToolResult.Ok($"Retrieved: {key}", value)
                : ToolResult.Failure($"Key '{key}' not found or vault is locked.");
        }

        private async Task<ToolResult> ExecuteDeleteAsync(ToolParameters p, CancellationToken ct)
        {
            var key = p.GetString("key");
            if (string.IsNullOrWhiteSpace(key))
                return ToolResult.Failure("Missing 'key'.");

            var ok = await _vault.DeleteAsync(key, ct);
            return ok
                ? ToolResult.Ok($"Deleted: {key}")
                : ToolResult.Failure($"Key '{key}' not found or vault is locked.");
        }

        private async Task<ToolResult> ExecuteListAsync(CancellationToken ct)
        {
            var keys = await _vault.ListKeysAsync(ct);
            return keys.Count > 0
                ? ToolResult.Ok($"Vault contains {keys.Count} key(s):", string.Join("\n", keys.Select(k => $"  - {k}")))
                : ToolResult.Ok("Vault is empty.");
        }

        private async Task<ToolResult> ExecuteLockAsync(CancellationToken ct)
        {
            var ok = await _vault.LockAsync(ct);
            return ok ? ToolResult.Ok("Credential vault locked.") : ToolResult.Failure("Failed to lock vault.");
        }

        private async Task<ToolResult> ExecuteUnlockAsync(ToolParameters p, CancellationToken ct)
        {
            var password = p.GetString("master_password");
            if (string.IsNullOrWhiteSpace(password))
                return ToolResult.Failure("Missing 'master_password'.");

            var ok = await _vault.UnlockAsync(password, ct);
            return ok ? ToolResult.Ok("Credential vault unlocked.") : ToolResult.Failure("Invalid master password.");
        }
    }
}