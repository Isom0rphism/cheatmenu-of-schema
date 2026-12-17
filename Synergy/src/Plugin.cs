using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using Il2CppInterop.Runtime.Injection;
using UnityEngine;

namespace LimtoSevenSynergyV2;

/// <summary>
/// Seven Association synergy W2-v2 candidate (0.2.1).
/// W1 read-only Seven counter plus selectively installed, strongly typed E1/E2 hooks.
/// The deployed W1 plugin remains a separate stable fallback until this candidate passes user-observed tests.
/// </summary>
[BepInPlugin(Guid, "Limto Seven Synergy V2", Version)]
public sealed class SevenSynergyV2Plugin : BasePlugin
{
    public const string Guid = "limto.sevensynergy.v2";
    public const string Version = "0.3.4";

    internal static ManualLogSource Log2;

    public override void Load()
    {
        Log2 = Log;
        var mode = SevenV2Config.Mode;
        Log.LogInfo($"[SevenV2] LimtoSevenSynergyV2 {Version} loading; mode={mode}");
        try
        {
            ClassInjector.RegisterTypeInIl2Cpp<SevenV2ProbeHost>();
            AddComponent<SevenV2ProbeHost>();
            Log.LogInfo("[SevenV2] SevenV2ProbeHost attached");
        }
        catch (System.Exception e)
        {
            Log.LogWarning("[SevenV2] probe host attach failed: " + e);
        }

        SevenBattleV2.Install(mode);
        SevenW3Battle.Install(mode);
    }
}

/// <summary>W1-equivalent read-only counter. Also refreshes SevenV2Probe.LastCount for the E2 typed hooks.</summary>
public sealed class SevenV2ProbeHost : MonoBehaviour
{
    private float _nextCheck;
    private int _lastCount = -1;
    private int _lastTier = -1;
    private string _lastSignature = "";
    private bool _lastFound;

    private void Update()
    {
        if (Time.unscaledTime < _nextCheck) return;
        _nextCheck = Time.unscaledTime + 0.75f;
        try
        {
            var snapshot = SevenV2Probe.ReadBattleSnapshot();
            if (!snapshot.Found)
            {
                if (_lastFound)
                {
                    _lastFound = false;
                    _lastSignature = "";
                    SevenSynergyV2Plugin.Log2.LogInfo("[SevenV2] battle manager not present / left battle");
                }
                return;
            }

            var sig = snapshot.Signature;
            if (!_lastFound || snapshot.Count != _lastCount || snapshot.Tier != _lastTier || sig != _lastSignature)
            {
                _lastFound = true;
                _lastCount = snapshot.Count;
                _lastTier = snapshot.Tier;
                _lastSignature = sig;
                SevenSynergyV2Plugin.Log2.LogInfo($"[SevenV2] count={snapshot.Count} tier={snapshot.Tier} units={snapshot.Summary}");
                SevenV2Probe.WriteState(snapshot);
            }
        }
        catch (System.Exception e)
        {
            SevenSynergyV2Plugin.Log2.LogWarning("[SevenV2] probe Update failed: " + e.Message);
        }
    }
}
