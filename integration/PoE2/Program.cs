using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

internal static class Program
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_VM_WRITE = 0x0020;
    private const uint PROCESS_VM_OPERATION = 0x0008;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;

    private const int GameStateCurrentStatePtr = 0x08;
    private const int GameStateStates = 0x48;
    private const int GameStateStateSlotStride = 0x10;
    private const int GameStateStateSlotCount = 12;
    private const int InGameStateAreaInstanceData = 0x290;
    private const int AreaInstanceLocalPlayer = 0x5C0;
    private const int EntityEntityDetailsPtr = 0x08;
    private const int EntityComponentList = 0x10;
    private const int EntityDetailsName = 0x08;
    private const int EntityDetailsComponentLookUpPtr = 0x28;
    private const int ComponentLookUpNameAndIndexBucket = 0x28;
    private const int ComponentLookUpEntryStride = 0x10;

    private static readonly byte?[] GameStatePattern =
        { 0x48, 0x39, 0x2D, null, null, null, null, 0x0F, 0x85 };

    private static readonly byte?[] EntityListOffsetPattern =
        { 0x48, 0x8B, 0x99, null, null, null, null, 0x48, 0x8B, 0x1B, 0x38, 0x53, 0x19 };

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr written);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int virtualKey);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    private sealed record ComponentInfo(string Name, int Index, long Address);

    private static int Main(string[] args)
    {
        var watchMode = args.Length >= 2 && args[0].Equals("watch", StringComparison.OrdinalIgnoreCase);
        var componentWatchMode = args.Length >= 2 && args[0].Equals("watch-components", StringComparison.OrdinalIgnoreCase);
        var projectileWatchMode = args.Length >= 2 && args[0].Equals("watch-projectiles", StringComparison.OrdinalIgnoreCase);
        var differentialMode = args.Length >= 2 && args[0].Equals("diff-components", StringComparison.OrdinalIgnoreCase);
        var explosionComponentDiffMode = args.Length >= 2 && args[0].Equals("diff-explosion-components", StringComparison.OrdinalIgnoreCase);
        var gealTraceMode = args.Length >= 2 && args[0].Equals("trace-geal-effect-target", StringComparison.OrdinalIgnoreCase);
        var areaEntityTraceMode = args.Length >= 2 && args[0].Equals("trace-area-entities", StringComparison.OrdinalIgnoreCase);
        var dynamicCullingTraceMode = args.Length >= 2 && args[0].Equals("trace-dynamic-culling", StringComparison.OrdinalIgnoreCase);
        var dynamicCullingToggleMode = args.Length >= 2 && args[0].Equals("toggle-dynamic-culling", StringComparison.OrdinalIgnoreCase);
        var dynamicCullingPulseMode = args.Length >= 2 && args[0].Equals("pulse-dynamic-culling", StringComparison.OrdinalIgnoreCase);
        var projectileEffectPackPulseMode = args.Length >= 2 && args[0].Equals("pulse-projectile-effectpack", StringComparison.OrdinalIgnoreCase);
        var projectileDisableEffectsPulseMode = args.Length >= 2 && args[0].Equals("pulse-projectile-disableeffects", StringComparison.OrdinalIgnoreCase);
        var localMuzzlePulseMode = args.Length >= 2 && args[0].Equals("pulse-local-muzzle", StringComparison.OrdinalIgnoreCase);
        var explosionDisableEffectsPulseMode = args.Length >= 2 && args[0].Equals("pulse-explosion-disableeffects", StringComparison.OrdinalIgnoreCase);
        var explosionParticleUnregisterPulseMode = args.Length >= 2 && args[0].Equals("pulse-explosion-particles", StringComparison.OrdinalIgnoreCase);
        var fullIncendiaryVfxPulseMode = args.Length >= 2 && args[0].Equals("pulse-incendiary-full-vfx", StringComparison.OrdinalIgnoreCase);
        var genericSkillVfxPulseMode = args.Length >= 2 && args[0].Equals("pulse-generic-vfx", StringComparison.OrdinalIgnoreCase);
        var genericSkillVfxV2PulseMode = args.Length >= 2 && args[0].Equals("pulse-generic-vfx-v2", StringComparison.OrdinalIgnoreCase);
        var genericSkillVfxV3PulseMode = args.Length >= 2 && args[0].Equals("pulse-generic-vfx-v3", StringComparison.OrdinalIgnoreCase);
        var genericSkillVfxV4PulseMode = args.Length >= 2 && args[0].Equals("pulse-generic-vfx-v4", StringComparison.OrdinalIgnoreCase);
        var genericSkillVfxV5PulseMode = args.Length >= 2 && args[0].Equals("pulse-generic-vfx-v5", StringComparison.OrdinalIgnoreCase);
        var effectOwnershipAuditMode = args.Length >= 2 && args[0].Equals("audit-effect-ownership", StringComparison.OrdinalIgnoreCase);
        var effectOwnershipSnapshotMode = args.Length >= 2 && args[0].Equals("audit-effect-ownership-snapshot", StringComparison.OrdinalIgnoreCase);
        var effectPackGateToggleMode = args.Length >= 2 && args[0].Equals("toggle-disable-effect-packs", StringComparison.OrdinalIgnoreCase);
        var particleF0ToggleMode = args.Length >= 2 && args[0].Equals("toggle-particle-f0", StringComparison.OrdinalIgnoreCase);
        var toggleMode = args.Length >= 2 && args[0].Equals("toggle", StringComparison.OrdinalIgnoreCase);
        var restoreFailedCandidateMode = args.Length >= 2 && args[0].Equals("restore-failed-candidate", StringComparison.OrdinalIgnoreCase);
        var watchSeconds = 20;
        int pid;

        if (watchMode || componentWatchMode || projectileWatchMode)
        {
            if (!int.TryParse(args[1], out pid) ||
                (args.Length >= 3 && (!int.TryParse(args[2], out watchSeconds) || watchSeconds is < 1 or > 120)))
            {
                var watchName = projectileWatchMode ? "watch-projectiles" : componentWatchMode ? "watch-components" : "watch";
                Console.Error.WriteLine($"Usage: PoE2EffectProbe {watchName} <pid> [seconds:1-120]");
                return 2;
            }
        }
        else if (differentialMode || explosionComponentDiffMode || gealTraceMode || areaEntityTraceMode || dynamicCullingTraceMode || dynamicCullingToggleMode || dynamicCullingPulseMode || projectileEffectPackPulseMode || projectileDisableEffectsPulseMode || localMuzzlePulseMode || explosionDisableEffectsPulseMode || explosionParticleUnregisterPulseMode || fullIncendiaryVfxPulseMode || genericSkillVfxPulseMode || genericSkillVfxV2PulseMode || genericSkillVfxV3PulseMode || genericSkillVfxV4PulseMode || genericSkillVfxV5PulseMode || effectOwnershipAuditMode || effectOwnershipSnapshotMode || effectPackGateToggleMode || particleF0ToggleMode)
        {
            if (args.Length != 2 || !int.TryParse(args[1], out pid))
            {
                var modeName = effectOwnershipSnapshotMode ? "audit-effect-ownership-snapshot" : effectOwnershipAuditMode ? "audit-effect-ownership" : genericSkillVfxV5PulseMode ? "pulse-generic-vfx-v5" : genericSkillVfxV4PulseMode ? "pulse-generic-vfx-v4" : genericSkillVfxV3PulseMode ? "pulse-generic-vfx-v3" : genericSkillVfxV2PulseMode ? "pulse-generic-vfx-v2" : genericSkillVfxPulseMode ? "pulse-generic-vfx" : fullIncendiaryVfxPulseMode ? "pulse-incendiary-full-vfx" : explosionParticleUnregisterPulseMode ? "pulse-explosion-particles" : explosionDisableEffectsPulseMode ? "pulse-explosion-disableeffects" : localMuzzlePulseMode ? "pulse-local-muzzle" : projectileDisableEffectsPulseMode ? "pulse-projectile-disableeffects" : projectileEffectPackPulseMode ? "pulse-projectile-effectpack" : effectPackGateToggleMode ? "toggle-disable-effect-packs" : particleF0ToggleMode ? "toggle-particle-f0" : dynamicCullingPulseMode ? "pulse-dynamic-culling" : dynamicCullingToggleMode ? "toggle-dynamic-culling" : dynamicCullingTraceMode ? "trace-dynamic-culling" : areaEntityTraceMode ? "trace-area-entities" : gealTraceMode ? "trace-geal-effect-target" : explosionComponentDiffMode ? "diff-explosion-components" : "diff-components";
                Console.Error.WriteLine($"Usage: PoE2EffectProbe {modeName} <pid>");
                return 2;
            }
        }
        else if (toggleMode || restoreFailedCandidateMode)
        {
            if (args.Length != 2 || !int.TryParse(args[1], out pid))
            {
                Console.Error.WriteLine($"Usage: PoE2EffectProbe {(restoreFailedCandidateMode ? "restore-failed-candidate" : "toggle")} <pid>");
                return 2;
            }
        }
        else if (args.Length != 1 || !int.TryParse(args[0], out pid))
        {
            Console.Error.WriteLine("Usage: PoE2EffectProbe <pid> | watch <pid> [seconds] | watch-components <pid> [seconds] | watch-projectiles <pid> [seconds] | diff-components <pid> | diff-explosion-components <pid> | trace-geal-effect-target <pid> | trace-area-entities <pid> | trace-dynamic-culling <pid> | toggle-dynamic-culling <pid> | pulse-dynamic-culling <pid> | pulse-projectile-effectpack <pid> | pulse-projectile-disableeffects <pid> | pulse-local-muzzle <pid> | pulse-explosion-disableeffects <pid> | pulse-explosion-particles <pid> | pulse-incendiary-full-vfx <pid> | pulse-generic-vfx <pid> | pulse-generic-vfx-v2 <pid> | pulse-generic-vfx-v3 <pid> | pulse-generic-vfx-v4 <pid> | pulse-generic-vfx-v5 <pid> | audit-effect-ownership <pid> | audit-effect-ownership-snapshot <pid> | toggle-disable-effect-packs <pid> | toggle-particle-f0 <pid> | toggle <pid> | restore-failed-candidate <pid>");
            return 2;
        }

        Process process;
        try { process = Process.GetProcessById(pid); }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Process lookup failed: {ex.Message}");
            return 3;
        }

        var processAccess = PROCESS_VM_READ | PROCESS_QUERY_INFORMATION;
        if (toggleMode || dynamicCullingToggleMode || dynamicCullingPulseMode || projectileEffectPackPulseMode || projectileDisableEffectsPulseMode || localMuzzlePulseMode || explosionDisableEffectsPulseMode || explosionParticleUnregisterPulseMode || fullIncendiaryVfxPulseMode || genericSkillVfxPulseMode || genericSkillVfxV2PulseMode || genericSkillVfxV3PulseMode || genericSkillVfxV4PulseMode || genericSkillVfxV5PulseMode || effectPackGateToggleMode || particleF0ToggleMode || restoreFailedCandidateMode) processAccess |= PROCESS_VM_WRITE | PROCESS_VM_OPERATION;
        var h = OpenProcess(processAccess, false, (uint)pid);
        if (h == IntPtr.Zero)
        {
            var code = Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"OpenProcess failed: {code} {new Win32Exception(code).Message}");
            return 4;
        }

        try
        {
            var module = process.MainModule ?? throw new InvalidOperationException("Main module unavailable.");
            var moduleBase = module.BaseAddress.ToInt64();
            if (!TryFindTextSection(h, moduleBase, out var textBase, out var textSize))
                throw new InvalidOperationException(".text section unavailable.");

            var slots = ScanForGameStateSlots(h, textBase, textSize);
            Console.WriteLine($"pid={pid} module=0x{moduleBase:X} gameStateCandidates={slots.Count}");

            foreach (var slot in slots)
            {
                var gameState = Ptr(h, slot);
                if (gameState == 0) continue;
                var player = ResolveLocalPlayer(h, gameState, out var inGameState, out var areaInstance);
                if (player == 0) continue;
                var metadata = ReadEntityMetadata(h, player);
                if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;

                Console.WriteLine($"inGameState=0x{inGameState:X} areaInstance=0x{areaInstance:X}");
                Console.WriteLine($"localPlayer=0x{player:X} metadata={metadata}");

                if (watchMode)
                {
                    WatchPotentialEffectEntities(h, areaInstance, player, watchSeconds);
                    return 0;
                }

                if (componentWatchMode)
                {
                    WatchEffectComponentChanges(h, areaInstance, player, watchSeconds);
                    return 0;
                }

                if (projectileWatchMode)
                {
                    WatchProjectileEntities(h, inGameState, areaInstance, player, textBase, textSize, watchSeconds);
                    return 0;
                }

                if (differentialMode)
                {
                    RunDifferentialComponentProbe(h, player);
                    return 0;
                }

                if (explosionComponentDiffMode)
                {
                    RunExplosionComponentDiff(h, areaInstance);
                    return 0;
                }

                if (gealTraceMode)
                {
                    TraceGealEffectTarget(h, player);
                    return 0;
                }

                if (areaEntityTraceMode)
                {
                    TraceAreaEntityCandidates(h, inGameState, areaInstance, player, textBase, textSize);
                    return 0;
                }

                if (dynamicCullingTraceMode)
                {
                    TraceDynamicCullingRegistry(h, moduleBase);
                    return 0;
                }

                if (dynamicCullingToggleMode || dynamicCullingPulseMode)
                {
                    RunDynamicCullingToggleProbe(h, moduleBase, dynamicCullingPulseMode);
                    return 0;
                }

                if (projectileEffectPackPulseMode)
                {
                    RunProjectileEffectPackPulse(h, areaInstance);
                    return 0;
                }

                if (projectileDisableEffectsPulseMode)
                {
                    RunProjectileDisableEffectsPulse(h, areaInstance);
                    return 0;
                }

                if (localMuzzlePulseMode)
                {
                    RunLocalMuzzlePulse(h, player);
                    return 0;
                }

                if (explosionDisableEffectsPulseMode)
                {
                    RunExplosionDisableEffectsPulse(h, areaInstance);
                    return 0;
                }

                if (explosionParticleUnregisterPulseMode)
                {
                    RunExplosionParticleUnregisterPulse(h, moduleBase, areaInstance);
                    return 0;
                }

                if (fullIncendiaryVfxPulseMode)
                {
                    RunIncendiaryFullVfxPulse(h, moduleBase, areaInstance, player);
                    return 0;
                }

                if (genericSkillVfxPulseMode || genericSkillVfxV2PulseMode || genericSkillVfxV3PulseMode || genericSkillVfxV4PulseMode || genericSkillVfxV5PulseMode)
                {
                    RunGenericSkillVfxPulse(
                        h,
                        moduleBase,
                        areaInstance,
                        player,
                        projectileParticlesOnly: genericSkillVfxV2PulseMode || genericSkillVfxV3PulseMode || genericSkillVfxV5PulseMode,
                        localOwnershipOnly: genericSkillVfxV3PulseMode || genericSkillVfxV4PulseMode || genericSkillVfxV5PulseMode,
                        allOwnedAoFamilies: genericSkillVfxV4PulseMode || genericSkillVfxV5PulseMode,
                        selectedCombatFamiliesOnly: genericSkillVfxV5PulseMode);
                    return 0;
                }

                if (effectOwnershipAuditMode || effectOwnershipSnapshotMode)
                {
                    RunEffectOwnershipAudit(h, areaInstance, player, snapshotOnly: effectOwnershipSnapshotMode);
                    return 0;
                }

                if (effectPackGateToggleMode)
                {
                    RunEffectPackDisableGateToggleProbe(h, player);
                    return 0;
                }

                if (particleF0ToggleMode)
                {
                    RunParticleF0ToggleProbe(h, player);
                    return 0;
                }

                if (restoreFailedCandidateMode)
                {
                    RestoreFailedDexAttachmentCandidate(h, player);
                    return 0;
                }

                if (toggleMode)
                {
                    RunF9Toggle(h, player);
                    return 0;
                }

                var components = EnumerateComponents(h, player);
                Console.WriteLine($"components={components.Count}");
                foreach (var c in components)
                {
                    var effectFlag = ReadByte(h, c.Address + 0x384);
                    var flagText = effectFlag is null ? "unreadable" : $"0x{effectFlag.Value:X2} bit80={((effectFlag.Value & 0x80) != 0)}";
                    Console.WriteLine($"COMP index={c.Index,3} addr=0x{c.Address:X} name={c.Name} byte+0x384={flagText}");
                }

                Console.WriteLine("--- effect-related candidate pointer scan (READ-ONLY) ---");
                foreach (var c in components.Where(c => IsInteresting(c.Name)))
                {
                    Console.WriteLine($"[{c.Name}] component=0x{c.Address:X}");
                    ScanPointerFields(h, c.Address, 0x500);
                }

                Console.WriteLine("--- AreaInstance entity-vector candidate scan (READ-ONLY) ---");
                ScanAreaForEntityVectors(h, areaInstance, player);

                Console.WriteLine("--- local-player pointer scan (READ-ONLY) ---");
                ScanPointerFields(h, player, 0x500);
                return 0;
            }

            Console.Error.WriteLine("No valid local player resolved.");
            return 5;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Probe failed: {ex.GetType().Name}: {ex.Message}");
            return 6;
        }
        finally
        {
            CloseHandle(h);
            process.Dispose();
        }
    }

    private static bool IsInteresting(string name) =>
        name.Contains("Anim", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Particle", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Effect", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("Render", StringComparison.OrdinalIgnoreCase);

    private sealed record EffectTarget(long Entity, string Metadata, long AnimatedRender);
    private sealed record EffectBitSnapshot(long Entity, string Metadata, bool OriginalBit);
    private sealed record WatchedComponent(long Entity, string Metadata, string Name, long Address);

    private static void TraceGealEffectTarget(IntPtr h, long localPlayer)
    {
        Console.WriteLine("GEAL_TRACE mode=READ_ONLY path=LocalPlayer->Animated->+0x350->AO->AnimatedRender->+0x384");

        var rootComponents = EnumerateComponents(h, localPlayer);
        var animated = rootComponents.FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
        if (animated is null)
        {
            Console.WriteLine("GEAL_TRACE FAIL reason=local-player Animated component not found");
            return;
        }

        var ao = Ptr(h, animated.Address + 0x350);
        Console.WriteLine($"GEAL_TRACE localPlayer=0x{localPlayer:X} Animated=0x{animated.Address:X} Animated+0x350=0x{ao:X}");
        if (!PlausiblePointer(ao))
        {
            Console.WriteLine("GEAL_TRACE FAIL reason=Animated+0x350 is not a plausible pointer");
            return;
        }

        var aoMetadata = ReadEntityMetadata(h, ao);
        var aoComponents = EnumerateComponents(h, ao);
        Console.WriteLine($"GEAL_TRACE ao=0x{ao:X} metadata={(string.IsNullOrWhiteSpace(aoMetadata) ? "<none>" : aoMetadata)} components={aoComponents.Count}");
        foreach (var c in aoComponents)
        {
            var vtable = Ptr(h, c.Address);
            var extra = c.Name.Equals("EffectPack", StringComparison.Ordinal)
                ? $" byte+0x2C={(ReadByte(h, c.Address + 0x2C) is byte epkFlag ? $"0x{epkFlag:X2}" : "unreadable")}" 
                : string.Empty;
            Console.WriteLine($"GEAL_AO_COMPONENT index={c.Index,3} addr=0x{c.Address:X} vtable=0x{vtable:X} name={c.Name}{extra}");
        }

        var effectPack = aoComponents.FirstOrDefault(c => c.Name.Equals("EffectPack", StringComparison.Ordinal));
        if (effectPack is not null)
        {
            var effectPackState = Ptr(h, effectPack.Address + 0x50);
            var disablePacks = PlausiblePointer(effectPackState) ? ReadByte(h, effectPackState + 0x2C) : null;
            var disableText = disablePacks is null ? "unreadable" : $"0x{disablePacks.Value:X2}";
            Console.WriteLine($"GEAL_TRACE EFFECTPACK component=0x{effectPack.Address:X} state@+0x50=0x{effectPackState:X} disable_effect_packs@state+0x2C={disableText}");
        }

        var animatedRender = aoComponents.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
        if (animatedRender is null)
        {
            Console.WriteLine("GEAL_TRACE FAIL reason=AO AnimatedRender component not found");
            return;
        }

        var flag = ReadByte(h, animatedRender.Address + 0x384);
        var flagText = flag is null ? "unreadable" : $"0x{flag.Value:X2} bit80={((flag.Value & 0x80) != 0)}";
        Console.WriteLine($"GEAL_TRACE TARGET AnimatedRender=0x{animatedRender.Address:X} flag@+0x384={flagText}");

        var oldTargets = CollectLocalEffectTargets(h, localPlayer);
        var sameAsOld = oldTargets.Any(t => t.AnimatedRender == animatedRender.Address);
        Console.WriteLine($"GEAL_TRACE comparison oldAttachmentTargets={oldTargets.Count} targetMatchesOldAttachment={sameAsOld}");
        foreach (var t in oldTargets.Take(8))
            Console.WriteLine($"GEAL_OLD_TARGET entity=0x{t.Entity:X} AnimatedRender=0x{t.AnimatedRender:X} metadata={t.Metadata}");

        Console.WriteLine("GEAL_TRACE complete READ_ONLY.");
    }

    private static void TraceAreaEntityCandidates(IntPtr h, long inGameState, long areaInstance, long localPlayer, long textBase, int textSize)
    {
        const int legacyEntityListOffset = 0xAF8;
        const int manualAreaInstanceOffset = 0x298;
        var currentOffsets = ScanForEntityListOffsets(h, textBase, textSize);
        var manualAreaInstance = Ptr(h, inGameState + manualAreaInstanceOffset);
        Console.WriteLine($"AREA_ENTITY_TRACE mode=READ_ONLY inGameState=0x{inGameState:X} area@+0x290=0x{areaInstance:X} area@+0x298=0x{manualAreaInstance:X} legacyCandidate=+0x{legacyEntityListOffset:X} signatureOffsets=[{string.Join(',', currentOffsets.Select(o => $"0x{o:X}"))}]");

        void InspectSignatureArea(long areaCandidate, string label)
        {
            if (!PlausiblePointer(areaCandidate)) return;
            foreach (var currentOffset in currentOffsets.Distinct())
            {
                var field = areaCandidate + currentOffset;
                var wrapper = Ptr(h, field);
                Console.WriteLine($"AREA_ENTITY_SIGNATURE area={label} base=0x{areaCandidate:X} +0x{currentOffset:X} field=0x{field:X} wrapper=0x{wrapper:X}");
                if (!PlausiblePointer(wrapper)) continue;

                var wrapperFirst = Ptr(h, wrapper);
                var awakeHead = Ptr(h, wrapper + 0x10);
                TryReadInt(h, wrapper + 0x18, out var awakeSize);
                var sleepHead = Ptr(h, wrapper + 0x20);
                Console.WriteLine($"  WRAPPER first=0x{wrapperFirst:X} awakeHead(+0x10)=0x{awakeHead:X} awakeSize(+0x18)={awakeSize} sleepHead(+0x20)=0x{sleepHead:X}");

                foreach (var candidate in new[] { wrapper, wrapperFirst, awakeHead, sleepHead }.Where(PlausiblePointer).Distinct())
                {
                    var raw = ReadBytes(h, candidate, 0x80);
                    if (raw is null) continue;
                    Console.WriteLine($"  CANDIDATE_OBJECT 0x{candidate:X}");
                    for (var inner = 0; inner + 8 <= raw.Length; inner += 8)
                    {
                        var value = BitConverter.ToInt64(raw, inner);
                        if (!PlausiblePointer(value)) continue;
                        var metadata = ReadEntityMetadata(h, value);
                        var suffix = metadata.StartsWith("Metadata/", StringComparison.Ordinal) ? $" metadata={metadata}" : string.Empty;
                        Console.WriteLine($"    +0x{inner:X}=0x{value:X}{suffix}");
                    }
                }
            }
        }

        InspectSignatureArea(areaInstance, "IGS+0x290");
        if (manualAreaInstance != areaInstance)
            InspectSignatureArea(manualAreaInstance, "IGS+0x298");

        void InspectVector(long header, string label)
        {
            if (!TryGetVectorShape(h, header, out var first, out var count, out var capacity)) return;
            var validMetadata = 0;
            var projectileLike = 0;
            var samples = new List<string>();
            var limit = (int)Math.Min(count, 512);
            for (var i = 0; i < limit; i++)
            {
                var entity = Ptr(h, first + i * 8L);
                if (!PlausiblePointer(entity)) continue;
                var metadata = ReadEntityMetadata(h, entity);
                if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
                validMetadata++;
                var components = EnumerateComponents(h, entity);
                var isProjectile = metadata.Contains("Projectile", StringComparison.OrdinalIgnoreCase) ||
                                   components.Any(c => c.Name.Contains("Projectile", StringComparison.OrdinalIgnoreCase));
                if (isProjectile) projectileLike++;
                if (samples.Count < 12)
                {
                    var compNames = string.Join(',', components.Where(c => c.Name.Contains("Projectile", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Effect", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Render", StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).Take(6));
                    samples.Add($"i={i} entity=0x{entity:X} metadata={metadata} comps=[{compNames}]");
                }
            }
            Console.WriteLine($"AREA_ENTITY_VECTOR label={label} header=0x{header:X} first=0x{first:X} count={count} capacity={capacity} validMetadata={validMetadata} projectileLike={projectileLike}");
            foreach (var sample in samples) Console.WriteLine($"  {sample}");
        }

        for (var off = 0xA80; off <= 0xB80; off += 8)
        {
            var field = areaInstance + off;
            var q0 = Ptr(h, field);
            if (off == legacyEntityListOffset || PlausiblePointer(q0))
                Console.WriteLine($"AREA_FIELD +0x{off:X}=0x{q0:X}");

            InspectVector(field, $"Area+0x{off:X}");
            if (!PlausiblePointer(q0)) continue;

            for (var inner = 0; inner <= 0x300; inner += 8)
                InspectVector(q0 + inner, $"Area+0x{off:X}->0x{q0:X}+0x{inner:X}");

            if (off != legacyEntityListOffset) continue;
            var raw = ReadBytes(h, q0, 0x100);
            if (raw is null) continue;
            for (var inner = 0; inner + 8 <= raw.Length; inner += 8)
            {
                var value = BitConverter.ToInt64(raw, inner);
                if (!PlausiblePointer(value)) continue;
                var metadata = ReadEntityMetadata(h, value);
                var suffix = metadata.StartsWith("Metadata/", StringComparison.Ordinal) ? $" metadata={metadata}" : string.Empty;
                Console.WriteLine($"  LEGACY_OWNER +0x{inner:X}=0x{value:X}{suffix}");
            }
        }

        DiscoverEntityTreeCandidates(h, new[]
        {
            (Address: inGameState, Label: "InGameState"),
            (Address: areaInstance, Label: "Area+0x290"),
            (Address: manualAreaInstance, Label: "Area+0x298"),
            (Address: localPlayer, Label: "LocalPlayer")
        }, currentOffsets);

        Console.WriteLine($"AREA_ENTITY_TRACE localPlayer=0x{localPlayer:X} complete READ_ONLY.");
    }

    private static void DiscoverEntityTreeCandidates(IntPtr h, IEnumerable<(long Address, string Label)> roots, IReadOnlyList<int> offsets)
    {
        bool LikelyHeap(long value)
        {
            var u = unchecked((ulong)value);
            return u is >= 0x100000000UL and < 0x700000000000UL;
        }

        var queue = new Queue<(long Address, string Path, int Depth)>();
        var seen = new HashSet<long>();
        foreach (var root in roots)
            if (LikelyHeap(root.Address)) queue.Enqueue((root.Address, root.Label, 0));

        var candidates = 0;
        var visited = 0;
        Console.WriteLine("AREA_ENTITY_GRAPH begin bounded pointer-graph search for current EntityList signature owner (READ_ONLY)");

        while (queue.Count > 0 && visited < 1600 && candidates < 24)
        {
            var item = queue.Dequeue();
            if (!seen.Add(item.Address)) continue;
            visited++;

            foreach (var offset in offsets.Distinct())
            {
                var wrapper = Ptr(h, item.Address + offset);
                if (!LikelyHeap(wrapper)) continue;
                var first = Ptr(h, wrapper);
                if (!LikelyHeap(first)) continue;
                var isNil = ReadByte(h, first + 0x19);
                var left = Ptr(h, first + 0x00);
                var parent = Ptr(h, first + 0x08);
                var right = Ptr(h, first + 0x10);
                var structuralPointers = new[] { left, parent, right }.Count(LikelyHeap);
                if (isNil is null || isNil.Value > 1 || structuralPointers == 0) continue;

                candidates++;
                TryReadInt(h, wrapper + 0x08, out var countAt08);
                var awakeHead = Ptr(h, wrapper + 0x10);
                TryReadInt(h, wrapper + 0x18, out var awakeSize);
                var sleepHead = Ptr(h, wrapper + 0x20);
                Console.WriteLine($"AREA_ENTITY_OWNER_CANDIDATE owner=0x{item.Address:X} path={item.Path} field=+0x{offset:X} wrapper=0x{wrapper:X} first=0x{first:X} isNil={isNil.Value} left=0x{left:X} parent=0x{parent:X} right=0x{right:X}");
                Console.WriteLine($"  ENTITY_LIST_FIELDS count@+0x08={countAt08} awakeHead@+0x10=0x{awakeHead:X} awakeSize@+0x18={awakeSize} sleepHead@+0x20=0x{sleepHead:X}");
                SampleEntityTree(h, wrapper, first);
                if (PlausiblePointer(awakeHead) && awakeHead != first) SampleEntityTree(h, wrapper, awakeHead);
                if (PlausiblePointer(sleepHead) && sleepHead != first && sleepHead != awakeHead) SampleEntityTree(h, wrapper, sleepHead);
            }

            if (item.Depth >= 2) continue;
            var scanSize = item.Depth == 0 ? 0x1000 : 0x600;
            var bytes = ReadBytes(h, item.Address, scanSize);
            if (bytes is null) continue;
            for (var off = 0; off + 8 <= bytes.Length; off += 8)
            {
                var value = BitConverter.ToInt64(bytes, off);
                if (!LikelyHeap(value) || seen.Contains(value)) continue;
                if (queue.Count > 2500) break;
                queue.Enqueue((value, $"{item.Path}->+0x{off:X}", item.Depth + 1));
            }
        }

        Console.WriteLine($"AREA_ENTITY_GRAPH complete visited={visited} ownerCandidates={candidates}");
    }

    private static void SampleEntityTree(IntPtr h, long wrapper, long first)
    {
        var firstIsNil = ReadByte(h, first + 0x19);
        var root = firstIsNil == 1 ? Ptr(h, first + 0x08) : first;
        if (!PlausiblePointer(root)) return;

        var queue = new Queue<long>();
        var seen = new HashSet<long>();
        queue.Enqueue(root);
        var nodes = 0;
        var metadataHits = 0;

        while (queue.Count > 0 && nodes < 96)
        {
            var node = queue.Dequeue();
            if (!PlausiblePointer(node) || !seen.Add(node)) continue;
            var isNil = ReadByte(h, node + 0x19);
            if (isNil == 1) continue;
            nodes++;

            var left = Ptr(h, node + 0x00);
            var right = Ptr(h, node + 0x10);
            if (PlausiblePointer(left)) queue.Enqueue(left);
            if (PlausiblePointer(right)) queue.Enqueue(right);

            for (var off = 0x20; off <= 0x70; off += 8)
            {
                var value = Ptr(h, node + off);
                if (!PlausiblePointer(value)) continue;
                var metadata = ReadEntityMetadata(h, value);
                if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
                metadataHits++;
                var components = EnumerateComponents(h, value);
                var projectileNames = string.Join(',', components.Where(c => c.Name.Contains("Projectile", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Effect", StringComparison.OrdinalIgnoreCase) || c.Name.Contains("Render", StringComparison.OrdinalIgnoreCase)).Select(c => c.Name).Take(8));
                Console.WriteLine($"  TREE_ENTITY node=0x{node:X} valueOff=+0x{off:X} entity=0x{value:X} metadata={metadata} comps=[{projectileNames}]");
                break;
            }
        }

        Console.WriteLine($"  TREE_SAMPLE wrapper=0x{wrapper:X} root=0x{root:X} nodes={nodes} metadataHits={metadataHits}");
    }

    private static void RestoreFailedDexAttachmentCandidate(IntPtr h, long localPlayer)
    {
        const string failedMetadata = "Metadata/Characters/Dex/DexFour.ao";
        var matched = 0;
        var restored = 0;
        foreach (var target in CollectLocalEffectTargets(h, localPlayer))
        {
            if (!string.Equals(target.Metadata, failedMetadata, StringComparison.Ordinal)) continue;
            matched++;
            var address = target.AnimatedRender + 0x384;
            var current = ReadByte(h, address);
            if (current is null) continue;
            if ((current.Value & 0x80) == 0)
            {
                Console.WriteLine($"RESTORE_FAILED_CANDIDATE already-clear entity=0x{target.Entity:X} animated=0x{target.AnimatedRender:X} byte=0x{current.Value:X2}");
                continue;
            }
            var desired = (byte)(current.Value & 0x7F);
            if (WriteByte(h, address, desired))
            {
                restored++;
                Console.WriteLine($"RESTORE_FAILED_CANDIDATE restored entity=0x{target.Entity:X} animated=0x{target.AnimatedRender:X} 0x{current.Value:X2}->0x{desired:X2}");
            }
        }
        Console.WriteLine($"RESTORE_FAILED_CANDIDATE complete matched={matched} restored={restored}");
    }

    private static void WatchProjectileEntities(IntPtr h, long inGameState, long areaInstance, long localPlayer, long textBase, int textSize, int seconds)
    {
        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out var entityMapHead, out var entityMapSize, out var metadataHits))
        {
            Console.WriteLine("PROJECTILE_WATCH FAIL reason=AreaInstance entity std::map could not be validated by shape + Metadata hits");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var currentHead = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(currentHead)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, currentHead, 12000);
        }

        void Report(long entity, string prefix)
        {
            var metadata = ReadEntityMetadata(h, entity);
            if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) return;
            var components = EnumerateComponents(h, entity);
            var projectileLike = metadata.Contains("Projectile", StringComparison.OrdinalIgnoreCase) ||
                                 components.Any(c => c.Name.Contains("Projectile", StringComparison.OrdinalIgnoreCase));
            var effectLike = components.Any(c =>
                c.Name.Equals("Animated", StringComparison.Ordinal) ||
                c.Name.Equals("ParticleEffects", StringComparison.Ordinal) ||
                c.Name.Equals("TrailsEffects", StringComparison.Ordinal) ||
                c.Name.Equals("EffectPack", StringComparison.Ordinal) ||
                c.Name.Equals("AnimatedRender", StringComparison.Ordinal));

            var componentNames = string.Join(',', components.Select(c => c.Name));
            Console.WriteLine($"{prefix} entity=0x{entity:X} projectileLike={projectileLike} effectLike={effectLike} metadata={metadata} components=[{componentNames}]");

            var animated = components.FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return;
            var ao = Ptr(h, animated.Address + 0x350);
            if (!PlausiblePointer(ao)) return;
            var aoMetadata = ReadEntityMetadata(h, ao);
            var aoComponents = EnumerateComponents(h, ao);
            var aoInteresting = aoComponents.Where(c =>
                c.Name.Equals("AnimatedRender", StringComparison.Ordinal) ||
                c.Name.Equals("ParticleEffects", StringComparison.Ordinal) ||
                c.Name.Equals("TrailsEffects", StringComparison.Ordinal) ||
                c.Name.Equals("VolumetricEffects", StringComparison.Ordinal) ||
                c.Name.Equals("EffectPack", StringComparison.Ordinal) ||
                c.Name.Equals("Lights", StringComparison.Ordinal)).ToList();
            Console.WriteLine($"  PROJECTILE_AO ao=0x{ao:X} metadata={(string.IsNullOrWhiteSpace(aoMetadata) ? "<none>" : aoMetadata)} effectComponents=[{string.Join(',', aoInteresting.Select(c => c.Name))}]");
            foreach (var c in aoInteresting)
            {
                if (c.Name.Equals("EffectPack", StringComparison.Ordinal))
                {
                    var state = Ptr(h, c.Address + 0x50);
                    var gate = PlausiblePointer(state) ? ReadByte(h, state + 0x2C) : null;
                    Console.WriteLine($"    AO_COMPONENT name={c.Name} addr=0x{c.Address:X} state=0x{state:X} disable_effect_packs={(gate is null ? "unreadable" : $"0x{gate.Value:X2}")}");
                }
                else
                {
                    Console.WriteLine($"    AO_COMPONENT name={c.Name} addr=0x{c.Address:X}");
                }
            }
        }

        var previous = CollectCurrent();
        if (previous.Count == 0)
        {
            Console.WriteLine("PROJECTILE_WATCH FAIL reason=validated AreaInstance entity map became empty/unreadable at baseline");
            return;
        }

        var detailed = new HashSet<long>();
        Console.WriteLine($"PROJECTILE_WATCH ready duration={seconds}s interval=5ms areaMap=+0x{entityMapOffset:X} head=0x{entityMapHead:X} declaredSize={entityMapSize} metadataHits={metadataHits} baselineEntities={previous.Count} localPlayerPresent={previous.Contains(localPlayer)} (READ-ONLY)");
        Console.WriteLine("PROJECTILE_WATCH ACTION=cast the same projectile skill repeatedly now; watcher will report entities created after baseline.");
        Console.Beep(1600, 220);

        var endAt = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < endAt)
        {
            Thread.Sleep(5);
            var current = CollectCurrent();
            if (current.Count == 0) continue;

            foreach (var entity in current.Except(previous))
            {
                if (detailed.Add(entity)) Report(entity, "NEW_ENTITY");
            }

            foreach (var entity in previous.Except(current))
            {
                if (!detailed.Contains(entity)) continue;
                var metadata = ReadEntityMetadata(h, entity);
                Console.WriteLine($"GONE_ENTITY entity=0x{entity:X} metadata={(string.IsNullOrWhiteSpace(metadata) ? "<unavailable>" : metadata)}");
            }

            previous = current;
        }

        Console.Beep(900, 100);
        Thread.Sleep(80);
        Console.Beep(900, 100);
        Console.WriteLine($"PROJECTILE_WATCH complete uniqueNewEntities={detailed.Count} READ_ONLY.");
    }

    private static bool TryResolveAreaEntityMap(IntPtr h, long areaInstance, out int mapOffset, out long head, out int declaredSize, out int metadataHits)
    {
        mapOffset = 0;
        head = 0;
        declaredSize = 0;
        metadataHits = 0;

        // Current public offsets are 0x6E0/0x6F0, but scan a tight window so minor patch drift
        // does not silently turn one stale constant into another. Validation is READ-ONLY.
        var offsets = new List<int> { 0x6E0, 0x6F0 };
        for (var off = 0x680; off <= 0x740; off += 8)
            if (!offsets.Contains(off)) offsets.Add(off);

        var bestScore = int.MinValue;
        foreach (var off in offsets)
        {
            var field = areaInstance + off;
            var candidateHead = Ptr(h, field);
            if (!PlausiblePointer(candidateHead)) continue;
            if (!TryReadInt(h, field + 0x08, out var size) || size <= 0 || size > 100000) continue;

            var isNil = ReadByte(h, candidateHead + 0x19);
            var root = Ptr(h, candidateHead + 0x08);
            if (isNil != 1 || !PlausiblePointer(root)) continue;

            var entities = CollectEntityPointersFromTree(h, candidateHead, Math.Min(12000, Math.Max(256, size + 64)));
            if (entities.Count == 0) continue;

            var hits = 0;
            var projectileLike = 0;
            var activeMetadata = 0;
            var passiveVisualMetadata = 0;
            var samples = new List<string>();
            foreach (var entity in entities.Take(2048))
            {
                var metadata = ReadEntityMetadata(h, entity);
                if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
                hits++;
                if (metadata.Contains("Projectile", StringComparison.OrdinalIgnoreCase)) projectileLike++;

                var active = metadata.Contains("/Monsters/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/Characters/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/Critters/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/Projectiles/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/Effects/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/NPC", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("/Chests/", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("WorldItem", StringComparison.OrdinalIgnoreCase) ||
                             metadata.Contains("AreaTransition", StringComparison.OrdinalIgnoreCase);
                if (active) activeMetadata++;
                else if (metadata.Contains("Doodad", StringComparison.OrdinalIgnoreCase) ||
                         metadata.Contains("/Terrain/", StringComparison.OrdinalIgnoreCase) ||
                         metadata.Contains("Hideout", StringComparison.OrdinalIgnoreCase) ||
                         metadata.Contains("/Environment/", StringComparison.OrdinalIgnoreCase)) passiveVisualMetadata++;

                if (samples.Count < 4) samples.Add(metadata);
            }

            Console.WriteLine($"AREA_MAP_CANDIDATE offset=+0x{off:X} head=0x{candidateHead:X} root=0x{root:X} declaredSize={size} walked={entities.Count} metadataHits={hits} activeMetadata={activeMetadata} passiveVisual={passiveVisualMetadata} projectileMetadata={projectileLike} samples=[{string.Join(" | ", samples)}]");

            if (hits == 0) continue;
            var activeRatioScore = activeMetadata * 1_000_000 / Math.Max(1, hits);
            var passiveRatioPenalty = passiveVisualMetadata * 500_000 / Math.Max(1, hits);
            var knownAwakeBonus = off == 0x6E0 ? 250_000 : 0;
            var score = activeRatioScore - passiveRatioPenalty + projectileLike * 100_000 + knownAwakeBonus + hits - Math.Abs(entities.Count - size);
            if (score <= bestScore) continue;
            bestScore = score;
            mapOffset = off;
            head = candidateHead;
            declaredSize = size;
            metadataHits = hits;
        }

        if (bestScore == int.MinValue) return false;
        Console.WriteLine($"AREA_MAP_SELECTED offset=+0x{mapOffset:X} head=0x{head:X} declaredSize={declaredSize} metadataHits={metadataHits} validation=shape+metadata READ_ONLY");
        return true;
    }

    private static bool TryResolveAwakeEntityTree(IntPtr h, long inGameState, long localPlayer, IReadOnlyList<int> entityListOffsets, out long owner, out long entityList, out long awakeRoot)
    {
        owner = 0;
        entityList = 0;
        awakeRoot = 0;
        var foundOwner = 0L;
        var foundEntityList = 0L;
        var foundAwakeRoot = 0L;

        bool LikelyHeap(long value)
        {
            var u = unchecked((ulong)value);
            return u is >= 0x100000000UL and < 0x700000000000UL;
        }

        bool ValidateOwner(long candidateOwner)
        {
            if (!LikelyHeap(candidateOwner)) return false;
            foreach (var offset in entityListOffsets.Distinct())
            {
                var list = Ptr(h, candidateOwner + offset);
                if (!LikelyHeap(list)) continue;
                var root = Ptr(h, list + 0x10);
                if (!LikelyHeap(root)) continue;
                var entities = CollectEntityPointersFromTree(h, root, 8000);
                if (!entities.Contains(localPlayer)) continue;
                foundOwner = candidateOwner;
                foundEntityList = list;
                foundAwakeRoot = root;
                return true;
            }
            return false;
        }

        // Fast path observed on the current build; validation prevents trusting a stale chain.
        var level1 = Ptr(h, inGameState + 0x300);
        if (LikelyHeap(level1) && ValidateOwner(Ptr(h, level1 + 0x408))) return true;

        // Fallback: bounded two-hop pointer graph. The valid owner is accepted only if its
        // signature-located entity tree actually contains the already-validated LocalPlayer.
        var queue = new Queue<(long Address, int Depth)>();
        var seen = new HashSet<long>();
        foreach (var seed in new[] { inGameState, localPlayer, Ptr(h, localPlayer + 0x78) })
            if (LikelyHeap(seed)) queue.Enqueue((seed, 0));

        var visited = 0;
        while (queue.Count > 0 && visited < 1800)
        {
            var item = queue.Dequeue();
            if (!seen.Add(item.Address)) continue;
            visited++;
            if (ValidateOwner(item.Address)) return true;
            if (item.Depth >= 2) continue;

            var scanSize = item.Depth == 0 ? 0x1000 : 0x600;
            var bytes = ReadBytes(h, item.Address, scanSize);
            if (bytes is null) continue;
            for (var off = 0; off + 8 <= bytes.Length; off += 8)
            {
                var value = BitConverter.ToInt64(bytes, off);
                if (!LikelyHeap(value) || seen.Contains(value)) continue;
                if (queue.Count > 2600) break;
                queue.Enqueue((value, item.Depth + 1));
            }
        }

        return false;
    }

    private static HashSet<long> CollectEntityPointersFromTree(IntPtr h, long firstNode, int maxNodes)
    {
        var result = new HashSet<long>();
        if (!PlausiblePointer(firstNode)) return result;

        var firstIsNil = ReadByte(h, firstNode + 0x19);
        var root = firstIsNil == 1 ? Ptr(h, firstNode + 0x08) : firstNode;
        if (!PlausiblePointer(root)) return result;

        var queue = new Queue<long>();
        var seenNodes = new HashSet<long>();
        queue.Enqueue(root);
        while (queue.Count > 0 && seenNodes.Count < maxNodes)
        {
            var node = queue.Dequeue();
            if (!PlausiblePointer(node) || !seenNodes.Add(node)) continue;
            var isNil = ReadByte(h, node + 0x19);
            if (isNil == 1) continue;

            var left = Ptr(h, node + 0x00);
            var right = Ptr(h, node + 0x10);
            if (PlausiblePointer(left)) queue.Enqueue(left);
            if (PlausiblePointer(right)) queue.Enqueue(right);

            var entity = Ptr(h, node + 0x28);
            if (PlausiblePointer(entity)) result.Add(entity);
        }
        return result;
    }

    private static void WatchEffectComponentChanges(IntPtr h, long areaInstance, long localPlayer, int seconds)
    {
        const int snapshotSize = 0x400;
        var headers = DiscoverEntityVectorHeaders(h, areaInstance, localPlayer);
        Console.WriteLine($"COMPONENT_WATCH headers={headers.Count} duration={seconds}s interval=100ms snapshot=0x{snapshotSize:X} (READ-ONLY)");

        Dictionary<long, WatchedComponent> CollectWatched()
        {
            var result = new Dictionary<long, WatchedComponent>();
            var entities = CollectEntitiesFromHeaders(h, headers);
            entities.Add(localPlayer);
            foreach (var target in CollectLocalEffectTargets(h, localPlayer))
                entities.Add(target.Entity);

            foreach (var entity in entities)
            {
                var metadata = ReadEntityMetadata(h, entity);
                if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
                foreach (var c in EnumerateComponents(h, entity))
                {
                    if (!c.Name.Equals("AnimatedRender", StringComparison.Ordinal) &&
                        !c.Name.Equals("ParticleEffects", StringComparison.Ordinal) &&
                        !c.Name.Equals("EffectPack", StringComparison.Ordinal)) continue;
                    result[c.Address] = new WatchedComponent(entity, metadata, c.Name, c.Address);
                }
            }
            return result;
        }

        var watched = CollectWatched();
        var snapshots = new Dictionary<long, byte[]>();
        foreach (var c in watched.Values.OrderBy(v => v.Metadata, StringComparer.Ordinal).ThenBy(v => v.Name, StringComparer.Ordinal))
        {
            var bytes = ReadBytes(h, c.Address, snapshotSize);
            if (bytes is null) continue;
            snapshots[c.Address] = bytes;
            var bit = bytes.Length > 0x384 ? ((bytes[0x384] & 0x80) != 0) : false;
            Console.WriteLine($"BASE_COMPONENT entity=0x{c.Entity:X} component={c.Name} addr=0x{c.Address:X} bit80@384={bit} metadata={c.Metadata}");
        }
        Console.WriteLine($"COMPONENT_WATCH baselineComponents={snapshots.Count}");

        var endAt = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < endAt)
        {
            Thread.Sleep(100);
            var currentWatched = CollectWatched();

            foreach (var c in currentWatched.Values)
            {
                var bytes = ReadBytes(h, c.Address, snapshotSize);
                if (bytes is null) continue;

                if (!snapshots.TryGetValue(c.Address, out var previous))
                {
                    snapshots[c.Address] = bytes;
                    Console.WriteLine($"NEW_COMPONENT entity=0x{c.Entity:X} component={c.Name} addr=0x{c.Address:X} metadata={c.Metadata}");
                    continue;
                }

                var changes = new List<string>();
                for (var i = 0; i < Math.Min(previous.Length, bytes.Length); i++)
                {
                    if (previous[i] == bytes[i]) continue;
                    if (changes.Count < 16)
                        changes.Add($"+0x{i:X}:{previous[i]:X2}>{bytes[i]:X2}");
                }
                if (changes.Count > 0)
                {
                    Console.WriteLine($"CHANGED_COMPONENT entity=0x{c.Entity:X} component={c.Name} addr=0x{c.Address:X} metadata={c.Metadata} changes={string.Join(',', changes)}");
                    snapshots[c.Address] = bytes;
                }
            }

            foreach (var oldAddress in watched.Keys.Except(currentWatched.Keys).ToArray())
            {
                var old = watched[oldAddress];
                Console.WriteLine($"GONE_COMPONENT entity=0x{old.Entity:X} component={old.Name} addr=0x{old.Address:X} metadata={old.Metadata}");
                snapshots.Remove(oldAddress);
            }

            watched = currentWatched;
        }

        Console.WriteLine("COMPONENT_WATCH complete.");
    }

    private static void RunDifferentialComponentProbe(IntPtr h, long localPlayer)
    {
        const int snapshotSize = 0x400;
        const int intervalMs = 100;
        const int idleSeconds = 5;
        const int castSeconds = 10;
        const int afterSeconds = 5;
        const int VkF6 = 0x75;
        const int VkEscape = 0x1B;

        var components = new Dictionary<long, WatchedComponent>();
        foreach (var target in CollectLocalEffectTargets(h, localPlayer))
        {
            foreach (var c in EnumerateComponents(h, target.Entity))
            {
                if (!c.Name.Equals("AnimatedRender", StringComparison.Ordinal) &&
                    !c.Name.Equals("ParticleEffects", StringComparison.Ordinal) &&
                    !c.Name.Equals("EffectPack", StringComparison.Ordinal)) continue;
                components[c.Address] = new WatchedComponent(target.Entity, target.Metadata, c.Name, c.Address);
            }
        }

        if (components.Count == 0)
        {
            Console.WriteLine("DIFF_COMPONENTS no local effect components found.");
            return;
        }

        Dictionary<long, byte[]> SnapshotAll()
        {
            var result = new Dictionary<long, byte[]>();
            foreach (var c in components.Values)
            {
                var bytes = ReadBytes(h, c.Address, snapshotSize);
                if (bytes is not null) result[c.Address] = bytes;
            }
            return result;
        }

        Dictionary<long, int[]> CapturePhase(string name, int seconds, Dictionary<long, byte[]> last)
        {
            var changes = components.Keys.ToDictionary(k => k, _ => new int[snapshotSize]);
            var samples = 0;
            var endAt = DateTime.UtcNow.AddSeconds(seconds);
            Console.WriteLine($"DIFF_PHASE={name} seconds={seconds}");
            while (DateTime.UtcNow < endAt)
            {
                Thread.Sleep(intervalMs);
                samples++;
                foreach (var c in components.Values)
                {
                    var current = ReadBytes(h, c.Address, snapshotSize);
                    if (current is null) continue;
                    if (!last.TryGetValue(c.Address, out var previous))
                    {
                        last[c.Address] = current;
                        continue;
                    }
                    var counts = changes[c.Address];
                    for (var i = 0; i < Math.Min(previous.Length, current.Length); i++)
                        if (previous[i] != current[i]) counts[i]++;
                    last[c.Address] = current;
                }
            }
            Console.WriteLine($"DIFF_PHASE={name} complete samples={samples}");
            return changes;
        }

        bool PointerLike(byte[] bytes, int offset)
        {
            var aligned = offset & ~7;
            if (aligned < 0 || aligned + 8 > bytes.Length) return false;
            return PlausiblePointer(BitConverter.ToInt64(bytes, aligned));
        }

        Console.WriteLine($"DIFF_COMPONENTS ready components={components.Count} snapshot=0x{snapshotSize:X} READ_ONLY");
        foreach (var c in components.Values.OrderBy(v => v.Metadata, StringComparer.Ordinal).ThenBy(v => v.Name, StringComparer.Ordinal))
            Console.WriteLine($"DIFF_TARGET component={c.Name} addr=0x{c.Address:X} metadata={c.Metadata}");
        Console.WriteLine("Press F6 once to start. Then stay IDLE for 5s; one long beep = CAST for 10s; two beeps = STOP and stay IDLE for 5s; three beeps = complete. ESC cancels.");

        while ((GetAsyncKeyState(VkF6) & 0x8000) != 0) Thread.Sleep(50);
        while ((GetAsyncKeyState(VkF6) & 0x8000) == 0)
        {
            if ((GetAsyncKeyState(VkEscape) & 0x8000) != 0)
            {
                Console.WriteLine("DIFF_COMPONENTS cancelled before start.");
                return;
            }
            Thread.Sleep(50);
        }
        while ((GetAsyncKeyState(VkF6) & 0x8000) != 0) Thread.Sleep(50);

        var last = SnapshotAll();
        var idleStart = last.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Clone());
        Console.Beep(650, 120);
        var idleChanges = CapturePhase("IDLE", idleSeconds, last);
        var idleEnd = last.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Clone());

        Console.Beep(1100, 450);
        var castChanges = CapturePhase("CAST", castSeconds, last);
        var castEnd = last.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Clone());

        Console.Beep(900, 130);
        Thread.Sleep(100);
        Console.Beep(900, 130);
        var afterChanges = CapturePhase("AFTER", afterSeconds, last);
        var afterEnd = last.ToDictionary(kv => kv.Key, kv => (byte[])kv.Value.Clone());

        Console.Beep(1200, 100);
        Thread.Sleep(80);
        Console.Beep(1200, 100);
        Thread.Sleep(80);
        Console.Beep(1200, 100);

        var candidates = new List<(int Score, WatchedComponent Component, int Offset, int Idle, int Cast, int After, byte IdleValue, byte CastValue, byte AfterValue, bool Returned)>();
        foreach (var c in components.Values)
        {
            if (!idleEnd.TryGetValue(c.Address, out var idleBytes) ||
                !castEnd.TryGetValue(c.Address, out var castBytes) ||
                !afterEnd.TryGetValue(c.Address, out var afterBytes)) continue;
            var idleCounts = idleChanges[c.Address];
            var castCounts = castChanges[c.Address];
            var afterCounts = afterChanges[c.Address];

            for (var off = 0; off < snapshotSize; off++)
            {
                var idleCount = idleCounts[off];
                var castCount = castCounts[off];
                var afterCount = afterCounts[off];
                if (idleCount != 0 || castCount == 0 || afterCount > 1) continue;
                if (PointerLike(idleBytes, off) || PointerLike(castBytes, off) || PointerLike(afterBytes, off)) continue;

                var returned = afterBytes[off] == idleBytes[off];
                var score = castCount * 10 + (returned ? 25 : 0) - afterCount * 3;
                candidates.Add((score, c, off, idleCount, castCount, afterCount, idleBytes[off], castBytes[off], afterBytes[off], returned));
            }
        }

        Console.WriteLine($"DIFF_COMPONENTS candidates={candidates.Count}");
        foreach (var x in candidates
                     .OrderByDescending(x => x.Score)
                     .ThenBy(x => x.Component.Name, StringComparer.Ordinal)
                     .ThenBy(x => x.Offset)
                     .Take(80))
        {
            Console.WriteLine($"DIFF_CANDIDATE score={x.Score} component={x.Component.Name} addr=0x{x.Component.Address:X} off=+0x{x.Offset:X} idleChanges={x.Idle} castChanges={x.Cast} afterChanges={x.After} values={x.IdleValue:X2}>{x.CastValue:X2}>{x.AfterValue:X2} returned={x.Returned} metadata={x.Component.Metadata}");
        }

        Console.WriteLine("DIFF_COMPONENTS complete READ_ONLY.");
    }

    private static void RunExplosionComponentDiff(IntPtr h, long areaInstance)
    {
        const string TargetAoMetadata = "Metadata/Effects/Spells/crossbow_incendiary/explosion.ao";
        const int AnimatedAoOffset = 0x350;
        const int snapshotSize = 0x500;
        const int waitSeconds = 20;
        const int sampleIntervalMs = 5;
        const int maxCaptureMs = 3000;
        var wantedNames = new HashSet<string>(StringComparer.Ordinal)
        {
            "ParticleEffects", "TrailsEffects", "VolumetricEffects", "Lights"
        };

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("EXPLOSION_DIFF FAIL reason=AreaInstance entity map not validated. READ_ONLY.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        bool TryResolveExplosion(long entity, out long ao, out Dictionary<string, long> components)
        {
            ao = 0;
            components = new Dictionary<string, long>(StringComparer.Ordinal);
            if (!ReadEntityMetadata(h, entity).Equals("Metadata/Effects/Effect", StringComparison.Ordinal)) return false;

            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;

            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao) || !ReadEntityMetadata(h, ao).Equals(TargetAoMetadata, StringComparison.Ordinal)) return false;

            foreach (var c in EnumerateComponents(h, ao))
                if (wantedNames.Contains(c.Name) && PlausiblePointer(c.Address)) components[c.Name] = c.Address;
            return components.Count > 0;
        }

        bool PointerLike(byte[] bytes, int offset)
        {
            var aligned = offset & ~7;
            if (aligned < 0 || aligned + 8 > bytes.Length) return false;
            return PlausiblePointer(BitConverter.ToInt64(bytes, aligned));
        }

        var previous = CollectCurrent();
        if (previous.Count == 0)
        {
            Console.WriteLine("EXPLOSION_DIFF FAIL reason=validated AreaInstance map became empty before capture. READ_ONLY.");
            return;
        }

        Console.WriteLine($"EXPLOSION_DIFF ready areaMap=+0x{entityMapOffset:X} wait={waitSeconds}s sample={sampleIntervalMs}ms snapshot=0x{snapshotSize:X} target={TargetAoMetadata} READ_ONLY.");
        Console.WriteLine("A HIGH BEEP means FIRE NOW. Fire the same skill until one impact/explosion occurs.");
        Console.Beep(1600, 220);

        long targetEntity = 0;
        long targetAo = 0;
        Dictionary<string, long>? targetComponents = null;
        var waitEnd = DateTime.UtcNow.AddSeconds(waitSeconds);
        while (DateTime.UtcNow < waitEnd && targetEntity == 0)
        {
            Thread.Sleep(sampleIntervalMs);
            var current = CollectCurrent();
            if (current.Count == 0) continue;
            foreach (var entity in current.Except(previous))
            {
                if (!TryResolveExplosion(entity, out var ao, out var components)) continue;
                targetEntity = entity;
                targetAo = ao;
                targetComponents = components;
                break;
            }
            previous = current;
        }

        if (targetEntity == 0 || targetComponents is null)
        {
            Console.WriteLine("EXPLOSION_DIFF FAIL reason=no new explosion.ao captured before timeout. READ_ONLY.");
            return;
        }

        Console.WriteLine($"EXPLOSION_DIFF CAPTURED entity=0x{targetEntity:X} ao=0x{targetAo:X} components={string.Join(',', targetComponents.OrderBy(kv => kv.Key).Select(kv => $"{kv.Key}@0x{kv.Value:X}"))}");

        var baseline = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var last = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        var changeCounts = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var firstChangeMs = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var lastChangeMs = new Dictionary<string, int[]>(StringComparer.Ordinal);
        var distinct = new Dictionary<string, HashSet<byte>[]>(StringComparer.Ordinal);

        foreach (var kv in targetComponents)
        {
            var bytes = ReadBytes(h, kv.Value, snapshotSize);
            if (bytes is null) continue;
            baseline[kv.Key] = bytes;
            last[kv.Key] = (byte[])bytes.Clone();
            changeCounts[kv.Key] = new int[snapshotSize];
            firstChangeMs[kv.Key] = Enumerable.Repeat(-1, snapshotSize).ToArray();
            lastChangeMs[kv.Key] = Enumerable.Repeat(-1, snapshotSize).ToArray();
            var sets = new HashSet<byte>[snapshotSize];
            for (var i = 0; i < snapshotSize; i++) sets[i] = new HashSet<byte> { bytes[i] };
            distinct[kv.Key] = sets;

            var vtable = Ptr(h, kv.Value);
            Console.WriteLine($"EXPLOSION_DIFF_TARGET component={kv.Key} addr=0x{kv.Value:X} vtable=0x{vtable:X}");
        }

        if (baseline.Count == 0)
        {
            Console.WriteLine("EXPLOSION_DIFF FAIL reason=target components became unreadable immediately after capture. READ_ONLY.");
            return;
        }

        var sw = Stopwatch.StartNew();
        var samples = 0;
        var lastEntityCheck = -1000;
        var endReason = "max-duration";
        while (sw.ElapsedMilliseconds < maxCaptureMs)
        {
            Thread.Sleep(sampleIntervalMs);
            var nowMs = (int)sw.ElapsedMilliseconds;
            samples++;
            var readableCount = 0;

            foreach (var kv in targetComponents)
            {
                if (!last.TryGetValue(kv.Key, out var previousBytes)) continue;
                var currentBytes = ReadBytes(h, kv.Value, snapshotSize);
                if (currentBytes is null) continue;
                readableCount++;

                var counts = changeCounts[kv.Key];
                var firstTimes = firstChangeMs[kv.Key];
                var lastTimes = lastChangeMs[kv.Key];
                var sets = distinct[kv.Key];
                var length = Math.Min(previousBytes.Length, currentBytes.Length);
                for (var i = 0; i < length; i++)
                {
                    if (previousBytes[i] == currentBytes[i]) continue;
                    counts[i]++;
                    if (firstTimes[i] < 0) firstTimes[i] = nowMs;
                    lastTimes[i] = nowMs;
                    if (sets[i].Count < 16) sets[i].Add(currentBytes[i]);
                }
                last[kv.Key] = currentBytes;
            }

            if (readableCount == 0)
            {
                endReason = "components-unreadable";
                break;
            }

            if (nowMs - lastEntityCheck >= 50)
            {
                lastEntityCheck = nowMs;
                if (!TryResolveExplosion(targetEntity, out var liveAo, out _) || liveAo != targetAo)
                {
                    endReason = "effect-expired";
                    break;
                }
            }
        }
        sw.Stop();
        var durationMs = (int)sw.ElapsedMilliseconds;

        var candidates = new List<(int Score, string Name, long Address, int Offset, int Changes, int Distinct, int FirstMs, int LastMs, int QuietTailMs, byte Start, byte End)>();
        var hot = new List<(int Changes, string Name, long Address, int Offset, int FirstMs, int LastMs, byte Start, byte End)>();

        foreach (var name in baseline.Keys)
        {
            var startBytes = baseline[name];
            var endBytes = last[name];
            var counts = changeCounts[name];
            var firstTimes = firstChangeMs[name];
            var lastTimes = lastChangeMs[name];
            var sets = distinct[name];
            var address = targetComponents[name];

            for (var off = 8; off < Math.Min(snapshotSize, Math.Min(startBytes.Length, endBytes.Length)); off++)
            {
                var changes = counts[off];
                if (changes == 0) continue;
                if (PointerLike(startBytes, off) || PointerLike(endBytes, off)) continue;

                hot.Add((changes, name, address, off, firstTimes[off], lastTimes[off], startBytes[off], endBytes[off]));

                var distinctCount = sets[off].Count;
                if (changes > 16 || distinctCount > 8) continue;
                var quietTail = lastTimes[off] < 0 ? 0 : Math.Max(0, durationMs - lastTimes[off]);
                var settledChanged = startBytes[off] != endBytes[off];
                var score = 80 - Math.Min(changes, 16) * 3
                            + (distinctCount <= 3 ? 25 : 0)
                            + (settledChanged ? 25 : 0)
                            + Math.Min(quietTail / 20, 30);
                candidates.Add((score, name, address, off, changes, distinctCount, firstTimes[off], lastTimes[off], quietTail, startBytes[off], endBytes[off]));
            }
        }

        Console.WriteLine($"EXPLOSION_DIFF complete durationMs={durationMs} samples={samples} endReason={endReason} candidates={candidates.Count} READ_ONLY.");
        foreach (var x in candidates
                     .OrderByDescending(x => x.Score)
                     .ThenBy(x => x.Name, StringComparer.Ordinal)
                     .ThenBy(x => x.Offset)
                     .Take(80))
        {
            Console.WriteLine($"EXPLOSION_DIFF_CANDIDATE score={x.Score} component={x.Name} addr=0x{x.Address:X} off=+0x{x.Offset:X} changes={x.Changes} distinct={x.Distinct} firstMs={x.FirstMs} lastMs={x.LastMs} quietTailMs={x.QuietTailMs} values={x.Start:X2}>{x.End:X2}");
        }

        Console.WriteLine("EXPLOSION_DIFF_HOT top non-pointer changing bytes (for float/counter follow-up):");
        foreach (var x in hot
                     .OrderByDescending(x => x.Changes)
                     .ThenBy(x => x.Name, StringComparer.Ordinal)
                     .ThenBy(x => x.Offset)
                     .Take(40))
        {
            Console.WriteLine($"EXPLOSION_DIFF_HOT component={x.Name} addr=0x{x.Address:X} off=+0x{x.Offset:X} changes={x.Changes} firstMs={x.FirstMs} lastMs={x.LastMs} values={x.Start:X2}>{x.End:X2}");
        }
        Console.Beep(850, 100);
    }

    private static void RunProjectileEffectPackPulse(IntPtr h, long areaInstance)
    {
        const string TargetProjectileMetadata = "Metadata/Projectiles/IncendiaryBoltPowerShot";
        const string TargetAoMetadata = "Metadata/Effects/Spells/crossbow_incendiary/projectile.ao";
        const int AnimatedAoOffset = 0x350;
        const int EffectPackStateOffset = 0x50;
        const int DisableEffectPacksOffset = 0x2C;
        var captureDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var pulseDuration = TimeSpan.FromSeconds(10);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("PROJECTILE_EPK_PULSE FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        long ResolveProjectileState(out long entity, out long ao, out long effectPack)
        {
            entity = 0;
            ao = 0;
            effectPack = 0;
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return 0;
            var entities = CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 128)));
            foreach (var candidate in entities)
            {
                var metadata = ReadEntityMetadata(h, candidate);
                if (!metadata.Equals(TargetProjectileMetadata, StringComparison.Ordinal)) continue;
                var animated = EnumerateComponents(h, candidate)
                    .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
                if (animated is null) continue;
                var candidateAo = Ptr(h, animated.Address + AnimatedAoOffset);
                if (!PlausiblePointer(candidateAo)) continue;
                var aoMetadata = ReadEntityMetadata(h, candidateAo);
                if (!aoMetadata.Equals(TargetAoMetadata, StringComparison.Ordinal)) continue;
                var candidateEffectPack = EnumerateComponents(h, candidateAo)
                    .FirstOrDefault(c => c.Name.Equals("EffectPack", StringComparison.Ordinal));
                if (candidateEffectPack is null) continue;
                var state = Ptr(h, candidateEffectPack.Address + EffectPackStateOffset);
                if (!PlausiblePointer(state)) continue;
                entity = candidate;
                ao = candidateAo;
                effectPack = candidateEffectPack.Address;
                return state;
            }
            return 0;
        }

        Console.WriteLine($"PROJECTILE_EPK_PULSE ready areaMap=+0x{entityMapOffset:X} declaredSize={declaredSize} metadataHits={metadataHits}.");
        Console.WriteLine("Fire the SAME projectile repeatedly now. The probe will capture projectile.ao, set disable_effect_packs=1 for 10s, then restore exactly.");
        Console.Beep(750, 100);

        long targetEntity = 0, targetAo = 0, targetEffectPack = 0;
        long state = 0;
        while (DateTime.UtcNow < captureDeadline)
        {
            state = ResolveProjectileState(out targetEntity, out targetAo, out targetEffectPack);
            if (state != 0) break;
            Thread.Sleep(25);
        }

        if (state == 0)
        {
            Console.WriteLine("PROJECTILE_EPK_PULSE FAIL reason=target projectile not observed within capture window; no write performed.");
            return;
        }

        var field = state + DisableEffectPacksOffset;
        var original = ReadByte(h, field);
        if (original is null)
        {
            Console.WriteLine("PROJECTILE_EPK_PULSE FAIL reason=disable_effect_packs unreadable; no write performed.");
            return;
        }

        var active = false;
        bool Restore()
        {
            if (!active) return true;
            var current = ReadByte(h, field);
            if (current is null)
            {
                Console.WriteLine("PROJECTILE_EPK_PULSE restore failed: field became unreadable; stopping further writes.");
                active = false;
                return false;
            }
            var wrote = WriteByte(h, field, original.Value);
            var verify = ReadByte(h, field);
            var ok = wrote && verify == original.Value;
            Console.WriteLine($"PROJECTILE_EPK_PULSE=BASELINE restored={ok} value={(verify is byte v ? $"0x{v:X2}" : "unreadable")}");
            active = false;
            if (ok) Console.Beep(850, 100);
            return ok;
        }

        try
        {
            var wrote = WriteByte(h, field, 1);
            var verified = ReadByte(h, field) == 1;
            active = wrote && verified;
            Console.WriteLine($"PROJECTILE_EPK_PULSE=OFF wrote={wrote} verified={verified} entity=0x{targetEntity:X} ao=0x{targetAo:X} EffectPack=0x{targetEffectPack:X} state=0x{state:X} saved=0x{original.Value:X2}");
            if (!active) return;
            Console.Beep(1150, 140);
            Console.WriteLine("PROJECTILE_EPK_PULSE ACTIVE=10s. Keep firing the SAME projectile now and compare the remaining visual layer.");

            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var current = ReadByte(h, field);
                if (current is null)
                {
                    Console.WriteLine("PROJECTILE_EPK_PULSE field became unreadable; ending pulse.");
                    break;
                }
                if (current.Value != 1)
                {
                    var liveState = ResolveProjectileState(out _, out _, out _);
                    if (liveState == state) WriteByte(h, field, 1);
                }
                if (DateTime.UtcNow >= nextStatus)
                {
                    Console.WriteLine($"PROJECTILE_EPK_PULSE_STATUS disable_effect_packs=0x{(ReadByte(h, field) ?? 0xFF):X2}");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(25);
            }
        }
        finally
        {
            Restore();
            Console.WriteLine("PROJECTILE_EPK_PULSE complete.");
        }
    }

    private static void RunProjectileDisableEffectsPulse(IntPtr h, long areaInstance)
    {
        const string TargetProjectileMetadata = "Metadata/Projectiles/IncendiaryBoltPowerShot";
        const string TargetAoMetadata = "Metadata/Effects/Spells/crossbow_incendiary/projectile.ao";
        const int AnimatedAoOffset = 0x350;
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        var captureDeadline = DateTime.UtcNow + TimeSpan.FromSeconds(15);
        var pulseDuration = TimeSpan.FromSeconds(20);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("PROJECTILE_GEAL_PULSE FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        List<(long Entity, long Ao, long AnimatedRender)> ResolveTargets()
        {
            var result = new List<(long Entity, long Ao, long AnimatedRender)>();
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return result;
            var entities = CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
            foreach (var candidate in entities)
            {
                if (!ReadEntityMetadata(h, candidate).Equals(TargetProjectileMetadata, StringComparison.Ordinal)) continue;
                var animated = EnumerateComponents(h, candidate)
                    .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
                if (animated is null) continue;
                var ao = Ptr(h, animated.Address + AnimatedAoOffset);
                if (!PlausiblePointer(ao)) continue;
                if (!ReadEntityMetadata(h, ao).Equals(TargetAoMetadata, StringComparison.Ordinal)) continue;
                var animatedRender = EnumerateComponents(h, ao)
                    .FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
                if (animatedRender is null) continue;
                result.Add((candidate, ao, animatedRender.Address));
            }
            return result;
        }

        var tracked = new Dictionary<long, (long Entity, long Ao, byte Original)>();
        var totalChanged = 0;
        var firstWrite = false;

        int ApplyDisableEffects()
        {
            var changed = 0;
            foreach (var target in ResolveTargets())
            {
                var field = target.AnimatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, field);
                if (current is null) continue;

                if (!tracked.TryGetValue(target.AnimatedRender, out var snapshot) ||
                    snapshot.Entity != target.Entity || snapshot.Ao != target.Ao)
                {
                    tracked[target.AnimatedRender] = (target.Entity, target.Ao, current.Value);
                }

                var desired = (byte)(current.Value | DisableEffectsBit);
                if (desired == current.Value) continue;
                if (!WriteByte(h, field, desired)) continue;
                var verify = ReadByte(h, field);
                if (verify is byte v && (v & DisableEffectsBit) != 0)
                {
                    changed++;
                    totalChanged++;
                    if (!firstWrite)
                    {
                        firstWrite = true;
                        Console.WriteLine($"PROJECTILE_GEAL_PULSE=OFF first=True entity=0x{target.Entity:X} ao=0x{target.Ao:X} AnimatedRender=0x{target.AnimatedRender:X} flag=0x{v:X2}");
                        Console.Beep(1150, 140);
                    }
                }
            }
            return changed;
        }

        void Restore()
        {
            var live = ResolveTargets().ToDictionary(x => x.AnimatedRender);
            var restored = 0;
            var alreadyBaseline = 0;
            var expired = 0;
            foreach (var pair in tracked)
            {
                var snapshot = pair.Value;
                if (!live.TryGetValue(pair.Key, out var target) ||
                    target.Entity != snapshot.Entity || target.Ao != snapshot.Ao)
                {
                    expired++;
                    continue;
                }

                var field = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, field);
                if (current is null)
                {
                    expired++;
                    continue;
                }
                if (current.Value == snapshot.Original)
                {
                    alreadyBaseline++;
                    continue;
                }
                if (WriteByte(h, field, snapshot.Original) && ReadByte(h, field) == snapshot.Original)
                    restored++;
            }
            Console.WriteLine($"PROJECTILE_GEAL_PULSE=BASELINE restored={restored} alreadyBaseline={alreadyBaseline} expiredTransient={expired} tracked={tracked.Count}");
            Console.Beep(850, 100);
        }

        Console.WriteLine($"PROJECTILE_GEAL_PULSE ready areaMap=+0x{entityMapOffset:X} declaredSize={declaredSize} metadataHits={metadataHits}.");
        Console.WriteLine("Fire the SAME projectile now. The probe will apply the game's own GEAL DisableEffects bit to each projectile.ao AnimatedRender for 10s, then restore surviving instances.");
        Console.Beep(750, 100);

        while (DateTime.UtcNow < captureDeadline && !firstWrite)
        {
            ApplyDisableEffects();
            if (!firstWrite) Thread.Sleep(20);
        }
        if (!firstWrite)
        {
            Console.WriteLine("PROJECTILE_GEAL_PULSE FAIL reason=target projectile not observed within capture window; no successful write.");
            Restore();
            return;
        }

        Console.WriteLine("PROJECTILE_GEAL_PULSE ACTIVE=10s. Keep firing the SAME projectile and compare the remaining trail/visual layer now.");
        var end = DateTime.UtcNow + pulseDuration;
        var nextStatus = DateTime.MinValue;
        try
        {
            while (DateTime.UtcNow < end)
            {
                var changed = ApplyDisableEffects();
                if (DateTime.UtcNow >= nextStatus)
                {
                    var liveTargets = ResolveTargets();
                    var bitSet = liveTargets.Count(t => (ReadByte(h, t.AnimatedRender + DisableEffectsFlagOffset) ?? 0) is byte b && (b & DisableEffectsBit) != 0);
                    Console.WriteLine($"PROJECTILE_GEAL_PULSE_STATUS live={liveTargets.Count} bit80={bitSet} newlyChanged={changed} totalChanged={totalChanged} tracked={tracked.Count}");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(15);
            }
        }
        finally
        {
            Restore();
            Console.WriteLine("PROJECTILE_GEAL_PULSE complete.");
        }
    }

    private static void RunExplosionDisableEffectsPulse(IntPtr h, long areaInstance)
    {
        const string TargetAoMetadata = "Metadata/Effects/Spells/crossbow_incendiary/explosion.ao";
        const int AnimatedAoOffset = 0x350;
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        const int EffectPackStateOffset = 0x50;
        const int DisableEffectPacksOffset = 0x2C;
        var pulseDuration = TimeSpan.FromSeconds(20);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("EXPLOSION_GEAL_PULSE FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        bool TryResolveExplosion(long entity, out long ao, out long animatedRender, out long effectPackState)
        {
            ao = 0;
            animatedRender = 0;
            effectPackState = 0;
            var metadata = ReadEntityMetadata(h, entity);
            if (!metadata.Equals("Metadata/Effects/Effect", StringComparison.Ordinal)) return false;

            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;

            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao)) return false;
            if (!ReadEntityMetadata(h, ao).Equals(TargetAoMetadata, StringComparison.Ordinal)) return false;

            var aoComponents = EnumerateComponents(h, ao);
            var render = aoComponents.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            if (render is null || !PlausiblePointer(render.Address)) return false;
            animatedRender = render.Address;

            var effectPack = aoComponents.FirstOrDefault(c => c.Name.Equals("EffectPack", StringComparison.Ordinal));
            if (effectPack is not null && PlausiblePointer(effectPack.Address))
            {
                var state = Ptr(h, effectPack.Address + EffectPackStateOffset);
                if (PlausiblePointer(state)) effectPackState = state;
            }
            return true;
        }

        var tracked = new Dictionary<long, (long Entity, long Ao, bool OriginalBit)>();
        var trackedEffectPackStates = new Dictionary<long, byte>();
        var previous = CollectCurrent();
        if (previous.Count == 0)
        {
            Console.WriteLine("EXPLOSION_GEAL_PULSE FAIL reason=validated AreaInstance map became empty before test; no write performed.");
            return;
        }

        var totalChanged = 0;
        var totalEffectPackChanged = 0;
        var firstWrite = false;

        int ApplyToNewExplosions(HashSet<long> current)
        {
            var changed = 0;
            foreach (var entity in current.Except(previous))
            {
                if (!TryResolveExplosion(entity, out var ao, out var animatedRender, out var effectPackState)) continue;

                var field = animatedRender + DisableEffectsFlagOffset;
                var currentFlag = ReadByte(h, field);
                if (currentFlag is null) continue;

                if (!tracked.ContainsKey(animatedRender))
                    tracked[animatedRender] = (entity, ao, (currentFlag.Value & DisableEffectsBit) != 0);

                var desired = (byte)(currentFlag.Value | DisableEffectsBit);
                if (desired != currentFlag.Value && WriteByte(h, field, desired))
                {
                    var verify = ReadByte(h, field);
                    if (verify is byte v && (v & DisableEffectsBit) != 0)
                    {
                        changed++;
                        totalChanged++;
                        if (!firstWrite)
                        {
                            firstWrite = true;
                            Console.WriteLine($"EXPLOSION_GEAL_PULSE=OFF first=True entity=0x{entity:X} ao=0x{ao:X} AnimatedRender=0x{animatedRender:X} flag=0x{v:X2}");
                        }
                    }
                }

                if (PlausiblePointer(effectPackState))
                {
                    var gateField = effectPackState + DisableEffectPacksOffset;
                    var currentGate = ReadByte(h, gateField);
                    if (currentGate is byte gate)
                    {
                        if (!trackedEffectPackStates.ContainsKey(effectPackState))
                            trackedEffectPackStates[effectPackState] = gate;

                        var desiredGate = (byte)(gate | 0x01);
                        if (desiredGate != gate && WriteByte(h, gateField, desiredGate) && ReadByte(h, gateField) == desiredGate)
                            totalEffectPackChanged++;
                    }
                }
            }
            return changed;
        }

        void Restore()
        {
            var current = CollectCurrent();
            var restored = 0;
            var alreadyBaseline = 0;
            var expired = 0;

            foreach (var pair in tracked)
            {
                var snapshot = pair.Value;
                if (!current.Contains(snapshot.Entity) ||
                    !TryResolveExplosion(snapshot.Entity, out var liveAo, out var liveRender, out _) ||
                    liveAo != snapshot.Ao || liveRender != pair.Key)
                {
                    expired++;
                    continue;
                }

                var field = pair.Key + DisableEffectsFlagOffset;
                var currentFlag = ReadByte(h, field);
                if (currentFlag is null)
                {
                    expired++;
                    continue;
                }

                var desired = snapshot.OriginalBit
                    ? (byte)(currentFlag.Value | DisableEffectsBit)
                    : (byte)(currentFlag.Value & 0x7F);

                if (desired == currentFlag.Value)
                {
                    alreadyBaseline++;
                    continue;
                }

                if (WriteByte(h, field, desired) && ReadByte(h, field) == desired)
                    restored++;
            }

            var effectPackRestored = 0;
            var effectPackAlreadyBaseline = 0;
            var effectPackUnreadable = 0;
            foreach (var pair in trackedEffectPackStates)
            {
                var gateField = pair.Key + DisableEffectPacksOffset;
                var currentGate = ReadByte(h, gateField);
                if (currentGate is null)
                {
                    effectPackUnreadable++;
                    continue;
                }
                if (currentGate.Value == pair.Value)
                {
                    effectPackAlreadyBaseline++;
                    continue;
                }
                if (WriteByte(h, gateField, pair.Value) && ReadByte(h, gateField) == pair.Value)
                    effectPackRestored++;
            }

            Console.WriteLine($"EXPLOSION_GEAL_PULSE=BASELINE restored={restored} alreadyBaseline={alreadyBaseline} expiredTransient={expired} tracked={tracked.Count} epkRestored={effectPackRestored} epkAlreadyBaseline={effectPackAlreadyBaseline} epkUnreadable={effectPackUnreadable} epkTracked={trackedEffectPackStates.Count}");
            Console.Beep(850, 100);
        }

        Console.WriteLine($"EXPLOSION_GEAL_PULSE ready areaMap=+0x{entityMapOffset:X} duration={pulseDuration.TotalSeconds:0}s target={TargetAoMetadata}.");
        Console.WriteLine("A HIGH BEEP means FIRE NOW. The probe will suppress newly-created explosion.ao using both GEAL AnimatedRender DisableEffects and its EffectPack disable gate.");
        Console.Beep(1600, 220);

        try
        {
            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var current = CollectCurrent();
                if (current.Count > 0)
                {
                    var newlyChanged = ApplyToNewExplosions(current);
                    if (DateTime.UtcNow >= nextStatus)
                    {
                        var liveTracked = tracked.Count(p => current.Contains(p.Value.Entity));
                        Console.WriteLine($"EXPLOSION_GEAL_PULSE_STATUS changedNow={newlyChanged} totalChanged={totalChanged} epkWrites={totalEffectPackChanged} epkTracked={trackedEffectPackStates.Count} tracked={tracked.Count} liveTracked={liveTracked} firstWrite={firstWrite}");
                        nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                    }
                    previous = current;
                }
                Thread.Sleep(3);
            }
        }
        finally
        {
            Restore();
            Console.WriteLine("EXPLOSION_GEAL_PULSE complete.");
        }
    }

    private static void RunIncendiaryFullVfxPulse(IntPtr h, long moduleBase, long areaInstance, long localPlayer)
    {
        const string TargetProjectileMetadata = "Metadata/Projectiles/IncendiaryBoltPowerShot";
        const string TargetProjectileAo = "Metadata/Effects/Spells/crossbow_incendiary/projectile.ao";
        const string TargetExplosionAo = "Metadata/Effects/Spells/crossbow_incendiary/explosion.ao";
        const string TargetMuzzleMetadata = "Metadata/Characters/Dex/DexFour.ao";
        const int AnimatedAoOffset = 0x350;
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        const long RendererWrapperRva = 0x468C538;
        const uint RendererActiveBit = 0x00000008;
        const uint RendererUnregisterBit = 0x00008000;
        var pulseDuration = TimeSpan.FromSeconds(15);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("FULL_VFX_PULSE FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        var rendererWrapper = moduleBase + RendererWrapperRva;
        var rendererRuntime = Ptr(h, rendererWrapper + 0x08);
        if (!PlausiblePointer(rendererRuntime))
        {
            Console.WriteLine($"FULL_VFX_PULSE FAIL reason=renderer runtime unavailable wrapper=0x{rendererWrapper:X}; no write performed.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        List<EffectTarget> ResolveMuzzleTargets() => CollectLocalEffectTargets(h, localPlayer)
            .Where(t => t.Metadata.Equals(TargetMuzzleMetadata, StringComparison.Ordinal) && PlausiblePointer(t.AnimatedRender))
            .ToList();

        bool TryResolveProjectile(long entity, out long ao, out long animatedRender)
        {
            ao = 0;
            animatedRender = 0;
            if (!ReadEntityMetadata(h, entity).Equals(TargetProjectileMetadata, StringComparison.Ordinal)) return false;
            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;
            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao) || !ReadEntityMetadata(h, ao).Equals(TargetProjectileAo, StringComparison.Ordinal)) return false;
            var render = EnumerateComponents(h, ao)
                .FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            if (render is null || !PlausiblePointer(render.Address)) return false;
            animatedRender = render.Address;
            return true;
        }

        bool TryResolveExplosion(long entity, out long ao, out long animatedRender, out long particleEffects)
        {
            ao = 0;
            animatedRender = 0;
            particleEffects = 0;
            if (!ReadEntityMetadata(h, entity).Equals("Metadata/Effects/Effect", StringComparison.Ordinal)) return false;
            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;
            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao) || !ReadEntityMetadata(h, ao).Equals(TargetExplosionAo, StringComparison.Ordinal)) return false;
            var components = EnumerateComponents(h, ao);
            var render = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            var particles = components.FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
            if (render is null || particles is null || !PlausiblePointer(render.Address) || !PlausiblePointer(particles.Address)) return false;
            animatedRender = render.Address;
            particleEffects = particles.Address;
            return true;
        }

        uint? ReadUInt32(long address)
        {
            var bytes = ReadBytes(h, address, 4);
            return bytes is null ? null : BitConverter.ToUInt32(bytes, 0);
        }

        ulong? ReadUInt64(long address)
        {
            var bytes = ReadBytes(h, address, 8);
            return bytes is null ? null : BitConverter.ToUInt64(bytes, 0);
        }

        bool WriteUInt32(long address, uint value)
        {
            var bytes = BitConverter.GetBytes(value);
            return WriteProcessMemory(h, new IntPtr(address), bytes, (UIntPtr)bytes.Length, out var written) &&
                   written.ToUInt64() == (ulong)bytes.Length;
        }

        HashSet<ulong> CollectParticleHandles(long component)
        {
            var result = new HashSet<ulong>();

            void ScanGroup(int beginOffset, int endOffset, int entryStride, int objectOffset)
            {
                var begin = Ptr(h, component + beginOffset);
                var end = Ptr(h, component + endOffset);
                if (!PlausiblePointer(begin) || !PlausiblePointer(end) || end < begin) return;
                var bytes = end - begin;
                if (bytes == 0 || bytes % entryStride != 0) return;
                var entryCount = bytes / entryStride;
                if (entryCount is <= 0 or > 256) return;

                for (long i = 0; i < entryCount; i++)
                {
                    var entry = begin + i * entryStride;
                    var resourceObject = Ptr(h, entry + objectOffset);
                    if (!PlausiblePointer(resourceObject)) continue;
                    var handleBegin = Ptr(h, resourceObject + 0x08);
                    var handleEnd = Ptr(h, resourceObject + 0x10);
                    if (!PlausiblePointer(handleBegin) || !PlausiblePointer(handleEnd) || handleEnd < handleBegin) continue;
                    var handleBytes = handleEnd - handleBegin;
                    if (handleBytes == 0 || handleBytes % 0x18 != 0) continue;
                    var handleCount = handleBytes / 0x18;
                    if (handleCount is <= 0 or > 1024) continue;

                    for (long j = 0; j < handleCount; j++)
                    {
                        var handle = ReadUInt64(handleBegin + j * 0x18 + 0x08);
                        if (handle is > 0) result.Add(handle.Value);
                    }
                }
            }

            ScanGroup(0x18, 0x20, 0x20, 0x10);
            ScanGroup(0x30, 0x38, 0x28, 0x10);
            ScanGroup(0x48, 0x50, 0x28, 0x10);
            ScanGroup(0x60, 0x68, 0x18, 0x08);
            ScanGroup(0x78, 0x80, 0x28, 0x18);
            ScanGroup(0x90, 0x98, 0x28, 0x18);
            return result;
        }

        bool TryResolveRendererSlot(ulong handle, out long slot, out uint flags)
        {
            slot = 0;
            flags = 0;
            var typeIndex = (int)(handle & 0x0F) - 1;
            if (typeIndex is < 0 or >= 8) return false;
            var generation = (uint)(handle >> 36);
            var handleIndex = (handle >> 8) & 0x0FFFFFFFUL;
            var pool = rendererRuntime + 0x60A0 + typeIndex * 0x1148L;
            var mapBegin = Ptr(h, pool + 0x420);
            var mapEnd = Ptr(h, pool + 0x428);
            if (!PlausiblePointer(mapBegin) || !PlausiblePointer(mapEnd) || mapEnd < mapBegin) return false;
            var mapBytes = mapEnd - mapBegin;
            if ((mapBytes & 3) != 0 || handleIndex >= (ulong)(mapBytes / 4)) return false;
            var slotIndex = ReadUInt32(mapBegin + (long)handleIndex * 4);
            if (slotIndex is null) return false;
            if (!TryReadLong(h, pool + 0x650, out var slotCount) || slotCount <= 0 || slotCount > 1_000_000 || slotIndex.Value >= (ulong)slotCount) return false;
            var generations = Ptr(h, pool + 0x08);
            var slots = Ptr(h, pool + 0x640);
            if (!PlausiblePointer(generations) || !PlausiblePointer(slots)) return false;
            var expectedGeneration = ReadUInt32(generations + (long)slotIndex.Value * 8 + 4);
            if (expectedGeneration is null || expectedGeneration.Value != generation) return false;
            slot = slots + (long)slotIndex.Value * 0x110;
            var currentFlags = ReadUInt32(slot + 0x90);
            if (currentFlags is null) return false;
            flags = currentFlags.Value;
            return true;
        }

        var initialEntities = CollectCurrent();
        var initialMuzzle = ResolveMuzzleTargets();
        if (initialEntities.Count == 0 || initialMuzzle.Count == 0)
        {
            Console.WriteLine($"FULL_VFX_PULSE FAIL reason=preflight failed entities={initialEntities.Count} muzzleTargets={initialMuzzle.Count}; no write performed.");
            return;
        }

        var trackedMuzzle = new Dictionary<long, (long Entity, bool OriginalBit)>();
        var trackedProjectile = new Dictionary<long, (long Entity, long Ao, bool OriginalBit)>();
        var trackedExplosion = new Dictionary<long, (long Entity, long Ao, bool OriginalBit)>();
        var trackedRenderer = new Dictionary<ulong, (long Slot, bool OriginalUnregisterBit)>();
        var seenProjectiles = new HashSet<long>();
        var seenExplosions = new HashSet<long>();
        var muzzleWrites = 0;
        var projectileWrites = 0;
        var explosionWrites = 0;
        var rendererWrites = 0;

        int ApplyMuzzle()
        {
            var writes = 0;
            foreach (var target in ResolveMuzzleTargets())
            {
                var address = target.AnimatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) continue;
                if (!trackedMuzzle.ContainsKey(target.AnimatedRender))
                    trackedMuzzle[target.AnimatedRender] = (target.Entity, (current.Value & DisableEffectsBit) != 0);
                var desired = (byte)(current.Value | DisableEffectsBit);
                if (desired == current.Value) continue;
                if (WriteByte(h, address, desired) && ReadByte(h, address) is byte verify && (verify & DisableEffectsBit) != 0)
                {
                    muzzleWrites++;
                    writes++;
                }
            }
            return writes;
        }

        int ApplyProjectile(long entity)
        {
            if (!TryResolveProjectile(entity, out var ao, out var animatedRender)) return 0;
            seenProjectiles.Add(entity);
            var address = animatedRender + DisableEffectsFlagOffset;
            var current = ReadByte(h, address);
            if (current is null) return 0;
            if (!trackedProjectile.ContainsKey(animatedRender))
                trackedProjectile[animatedRender] = (entity, ao, (current.Value & DisableEffectsBit) != 0);
            var desired = (byte)(current.Value | DisableEffectsBit);
            if (desired == current.Value) return 0;
            if (!WriteByte(h, address, desired) || ReadByte(h, address) is not byte verify || (verify & DisableEffectsBit) == 0) return 0;
            projectileWrites++;
            return 1;
        }

        int ApplyExplosion(long entity)
        {
            if (!TryResolveExplosion(entity, out var ao, out var animatedRender, out var particleEffects)) return 0;
            seenExplosions.Add(entity);
            var writes = 0;
            var address = animatedRender + DisableEffectsFlagOffset;
            var current = ReadByte(h, address);
            if (current is byte currentByte)
            {
                if (!trackedExplosion.ContainsKey(animatedRender))
                    trackedExplosion[animatedRender] = (entity, ao, (currentByte & DisableEffectsBit) != 0);
                var desired = (byte)(currentByte | DisableEffectsBit);
                if (desired != currentByte && WriteByte(h, address, desired) &&
                    ReadByte(h, address) is byte verify && (verify & DisableEffectsBit) != 0)
                {
                    explosionWrites++;
                    writes++;
                }
            }

            foreach (var handle in CollectParticleHandles(particleEffects))
            {
                if (!TryResolveRendererSlot(handle, out var slot, out var flags)) continue;
                if ((flags & RendererActiveBit) == 0) continue;
                if (!trackedRenderer.ContainsKey(handle))
                    trackedRenderer[handle] = (slot, (flags & RendererUnregisterBit) != 0);
                var desired = flags | RendererUnregisterBit;
                if (desired == flags) continue;
                if (!WriteUInt32(slot + 0x90, desired)) continue;
                var verify = ReadUInt32(slot + 0x90);
                if (verify is uint verified && (verified & RendererUnregisterBit) != 0)
                {
                    rendererWrites++;
                    writes++;
                }
            }
            return writes;
        }

        void RestoreAnimated<T>(Dictionary<long, T> snapshots, Func<T, (long Entity, long Ao, bool OriginalBit)> unpack, Func<long, (bool Found, long Entity, long Ao)> resolveLive, string label)
        {
            var restored = 0;
            var expired = 0;
            foreach (var pair in snapshots)
            {
                var snapshot = unpack(pair.Value);
                var live = resolveLive(pair.Key);
                if (!live.Found || live.Entity != snapshot.Entity || live.Ao != snapshot.Ao)
                {
                    expired++;
                    continue;
                }
                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { expired++; continue; }
                var desired = snapshot.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired)) restored++;
            }
            Console.WriteLine($"FULL_VFX_RESTORE {label} restored={restored} expired={expired} tracked={snapshots.Count}");
        }

        void RestoreAll()
        {
            var liveMuzzle = ResolveMuzzleTargets().ToDictionary(t => t.AnimatedRender);
            var muzzleRestored = 0;
            var muzzleExpired = 0;
            foreach (var pair in trackedMuzzle)
            {
                if (!liveMuzzle.TryGetValue(pair.Key, out var target) || target.Entity != pair.Value.Entity)
                {
                    muzzleExpired++;
                    continue;
                }
                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { muzzleExpired++; continue; }
                var desired = pair.Value.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired)) muzzleRestored++;
            }
            Console.WriteLine($"FULL_VFX_RESTORE muzzle restored={muzzleRestored} expired={muzzleExpired} tracked={trackedMuzzle.Count}");

            var currentEntities = CollectCurrent();
            RestoreAnimated(
                trackedProjectile,
                x => (x.Entity, x.Ao, x.OriginalBit),
                render =>
                {
                    foreach (var entity in currentEntities)
                        if (TryResolveProjectile(entity, out var ao, out var liveRender) && liveRender == render) return (true, entity, ao);
                    return (false, 0L, 0L);
                },
                "projectile");
            RestoreAnimated(
                trackedExplosion,
                x => (x.Entity, x.Ao, x.OriginalBit),
                render =>
                {
                    foreach (var entity in currentEntities)
                        if (TryResolveExplosion(entity, out var ao, out var liveRender, out _) && liveRender == render) return (true, entity, ao);
                    return (false, 0L, 0L);
                },
                "explosion");

            var rendererRestored = 0;
            var rendererExpired = 0;
            foreach (var pair in trackedRenderer)
            {
                if (!TryResolveRendererSlot(pair.Key, out var slot, out var flags) || slot != pair.Value.Slot)
                {
                    rendererExpired++;
                    continue;
                }
                var desired = pair.Value.OriginalUnregisterBit ? flags | RendererUnregisterBit : flags & ~RendererUnregisterBit;
                if (desired == flags || (WriteUInt32(slot + 0x90, desired) && ReadUInt32(slot + 0x90) == desired)) rendererRestored++;
            }
            Console.WriteLine($"FULL_VFX_RESTORE renderer restored={rendererRestored} expired={rendererExpired} tracked={trackedRenderer.Count}");
            Console.Beep(850, 100);
        }

        var preflightMuzzleWrites = ApplyMuzzle();
        var verifiedMuzzle = ResolveMuzzleTargets();
        var verifiedMuzzleBits = verifiedMuzzle.Count(t => (ReadByte(h, t.AnimatedRender + DisableEffectsFlagOffset) ?? 0) is byte b && (b & DisableEffectsBit) != 0);
        if (verifiedMuzzle.Count == 0 || verifiedMuzzleBits != verifiedMuzzle.Count)
        {
            Console.WriteLine($"FULL_VFX_PULSE FAIL reason=muzzle preflight did not verify all targets live={verifiedMuzzle.Count} bit80={verifiedMuzzleBits}; restoring.");
            RestoreAll();
            return;
        }

        Console.WriteLine($"FULL_VFX_PULSE READY areaMap=+0x{entityMapOffset:X} metadataHits={metadataHits} rendererRuntime=0x{rendererRuntime:X} duration={pulseDuration.TotalSeconds:0}s muzzlePreflightWrites={preflightMuzzleWrites}.");
        Console.WriteLine("HIGH BEEP = FIRE NOW. Combined suppression is active: muzzle + projectile trail + explosion AnimatedRender + explosion particle handles. Projectile body is intentionally preserved.");
        Console.Beep(1850, 300);

        try
        {
            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var writesNow = ApplyMuzzle();
                var currentEntities = CollectCurrent();
                foreach (var entity in currentEntities)
                {
                    writesNow += ApplyProjectile(entity);
                    writesNow += ApplyExplosion(entity);
                }

                if (DateTime.UtcNow >= nextStatus)
                {
                    Console.WriteLine($"FULL_VFX_STATUS writesNow={writesNow} muzzleWrites={muzzleWrites} projectiles={seenProjectiles.Count} projectileWrites={projectileWrites} explosions={seenExplosions.Count} explosionWrites={explosionWrites} rendererWrites={rendererWrites} rendererTracked={trackedRenderer.Count}");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(2);
            }
        }
        finally
        {
            RestoreAll();
            Console.WriteLine($"FULL_VFX_PULSE complete muzzleWrites={muzzleWrites} projectiles={seenProjectiles.Count} projectileWrites={projectileWrites} explosions={seenExplosions.Count} explosionWrites={explosionWrites} rendererWrites={rendererWrites}.");
        }
    }

    private static void RunEffectOwnershipAudit(IntPtr h, long areaInstance, long localPlayer, bool snapshotOnly = false)
    {
        const int AnimatedAoOffset = 0x350;
        const int PositionedReactionOffset = 0x1E0;
        var duration = snapshotOnly ? TimeSpan.FromMilliseconds(300) : TimeSpan.FromSeconds(25);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("OWNERSHIP_AUDIT FAIL reason=AreaInstance entity map not validated; READ_ONLY.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        var localComponents = EnumerateComponents(h, localPlayer);
        var localAnchors = new Dictionary<long, string>();
        void AddLocalAnchor(long address, string name)
        {
            if (PlausiblePointer(address) && !localAnchors.ContainsKey(address)) localAnchors[address] = name;
        }
        AddLocalAnchor(localPlayer, "LocalPlayer");
        AddLocalAnchor(Ptr(h, localPlayer + 0x08), "LocalPlayer.Details");
        AddLocalAnchor(Ptr(h, localPlayer + 0x10), "LocalPlayer.ComponentLookup");
        foreach (var component in localComponents) AddLocalAnchor(component.Address, "LocalPlayer." + component.Name);

        string FindLocalAnchorRefs(long address, int byteCount)
        {
            if (!PlausiblePointer(address) || byteCount <= 0) return string.Empty;
            var bytes = ReadBytes(h, address, byteCount);
            if (bytes is null || bytes.Length < 8) return string.Empty;
            var hits = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i + 8 <= bytes.Length; i += 8)
            {
                var value = BitConverter.ToInt64(bytes, i);
                if (localAnchors.TryGetValue(value, out var anchorName)) hits.Add(anchorName);
            }
            return string.Join("+", hits.OrderBy(x => x, StringComparer.Ordinal));
        }

        string FindIndirectLocalAnchorRefs(long address, int byteCount)
        {
            if (!PlausiblePointer(address) || byteCount <= 0) return string.Empty;
            var bytes = ReadBytes(h, address, byteCount);
            if (bytes is null || bytes.Length < 8) return string.Empty;
            var hits = new List<string>();
            var visited = new HashSet<long>();
            for (var i = 0; i + 8 <= bytes.Length && hits.Count < 12; i += 8)
            {
                var intermediate = BitConverter.ToInt64(bytes, i);
                if (!PlausiblePointer(intermediate) || !visited.Add(intermediate)) continue;
                var innerBytes = ReadBytes(h, intermediate, 0x100);
                if (innerBytes is null || innerBytes.Length < 8) continue;
                for (var j = 0; j + 8 <= innerBytes.Length && hits.Count < 12; j += 8)
                {
                    var innerValue = BitConverter.ToInt64(innerBytes, j);
                    if (localAnchors.TryGetValue(innerValue, out var anchorName))
                        hits.Add($"+0x{i:X}->0x{intermediate:X}+0x{j:X}->{anchorName}");
                }
            }
            return string.Join("+", hits);
        }

        string FindAwakeEntityRefs(long self, List<ComponentInfo> components, HashSet<long> currentEntities)
        {
            var hits = new List<string>();
            foreach (var component in components)
            {
                var bytes = ReadBytes(h, component.Address, 0x300);
                if (bytes is null || bytes.Length < 8) continue;
                for (var i = 0; i + 8 <= bytes.Length && hits.Count < 20; i += 8)
                {
                    var value = BitConverter.ToInt64(bytes, i);
                    if (value == self || !currentEntities.Contains(value)) continue;
                    var metadata = ReadEntityMetadata(h, value);
                    if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
                    hits.Add($"{component.Name}+0x{i:X}->0x{value:X}:{metadata}");
                }
            }
            return hits.Count == 0 ? "none" : string.Join(",", hits.Distinct(StringComparer.Ordinal));
        }

        (byte? Raw, int? Masked, bool? Friendly) ReadReaction(List<ComponentInfo> components)
        {
            var positioned = components.FirstOrDefault(c => c.Name.Equals("Positioned", StringComparison.Ordinal));
            if (positioned is null || !PlausiblePointer(positioned.Address)) return (null, null, null);
            var raw = ReadByte(h, positioned.Address + PositionedReactionOffset);
            if (raw is null) return (null, null, null);
            var masked = raw.Value & 0x7F;
            return (raw.Value, masked, masked == 1);
        }

        string ResolveAo(List<ComponentInfo> components, out List<ComponentInfo> aoComponents)
        {
            aoComponents = new List<ComponentInfo>();
            var animated = components.FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null || !PlausiblePointer(animated.Address)) return string.Empty;
            var ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao)) return string.Empty;
            var metadata = ReadEntityMetadata(h, ao);
            if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) return string.Empty;
            aoComponents = EnumerateComponents(h, ao);
            return metadata;
        }

        string LocalRefFingerprint(long entity, List<ComponentInfo> components, List<ComponentInfo> aoComponents)
        {
            var hits = new List<string>();
            var entityRefs = FindLocalAnchorRefs(entity, 0x200);
            if (!string.IsNullOrEmpty(entityRefs)) hits.Add("Entity->" + entityRefs);
            var entityIndirect = FindIndirectLocalAnchorRefs(entity, 0x200);
            if (!string.IsNullOrEmpty(entityIndirect)) hits.Add("Entity(indirect)->" + entityIndirect);
            foreach (var component in components)
            {
                var refs = FindLocalAnchorRefs(component.Address, 0x300);
                if (!string.IsNullOrEmpty(refs)) hits.Add(component.Name + "->" + refs);
                var indirect = FindIndirectLocalAnchorRefs(component.Address, 0x300);
                if (!string.IsNullOrEmpty(indirect)) hits.Add(component.Name + "(indirect)->" + indirect);
            }
            foreach (var component in aoComponents)
            {
                var refs = FindLocalAnchorRefs(component.Address, 0x280);
                if (!string.IsNullOrEmpty(refs)) hits.Add("AO:" + component.Name + "->" + refs);
            }
            return hits.Count == 0 ? "none" : string.Join(",", hits.Distinct(StringComparer.Ordinal));
        }

        var baseline = CollectCurrent();
        var seen = snapshotOnly ? new HashSet<long>() : new HashSet<long>(baseline);
        var fingerprints = new Dictionary<string, int>(StringComparer.Ordinal);
        var relevant = 0;
        var friendly = 0;
        var nonFriendly = 0;
        var unknownReaction = 0;
        var directLocalRefs = 0;

        var localReaction = ReadReaction(localComponents);
        Console.WriteLine($"OWNERSHIP_AUDIT READY READ_ONLY snapshotOnly={snapshotOnly} areaMap=+0x{entityMapOffset:X} metadataHits={metadataHits} baseline={baseline.Count} localPlayer=0x{localPlayer:X} localReactionRaw={(localReaction.Raw is byte lr ? $"0x{lr:X2}" : "NA")} localReactionMasked={(localReaction.Masked?.ToString() ?? "NA")} localFriendly={(localReaction.Friendly?.ToString() ?? "NA")} duration={duration.TotalSeconds:0.###}s.");
        if (!snapshotOnly)
        {
            Console.WriteLine("HIGH BEEP = CAST PLAYER SKILLS NOW. Audit records Reaction + AO + components + LocalPlayer ownership references. No writes are possible in this mode.");
            Console.Beep(1900, 320);
        }
        else
        {
            Console.WriteLine("OWNERSHIP_SNAPSHOT scanning already-live non-friendly/unknown projectile/effect entities. No beep, no writes, no user action required.");
        }

        var end = DateTime.UtcNow + duration;
        while (DateTime.UtcNow < end)
        {
            var currentEntities = CollectCurrent();
            foreach (var entity in currentEntities)
            {
                if (!seen.Add(entity)) continue;
                var metadata = ReadEntityMetadata(h, entity);
                var projectile = metadata.StartsWith("Metadata/Projectiles/", StringComparison.OrdinalIgnoreCase);
                var effect = metadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase);
                if (!projectile && !effect) continue;

                var components = EnumerateComponents(h, entity);
                if (components.Count == 0) continue;
                var aoMetadata = ResolveAo(components, out var aoComponents);
                var reaction = ReadReaction(components);
                if (snapshotOnly && reaction.Friendly == true) continue;
                var localRefs = LocalRefFingerprint(entity, components, aoComponents);
                var awakeRefs = FindAwakeEntityRefs(entity, components, currentEntities);
                var componentNames = string.Join(",", components.Select(c => c.Name));
                var aoComponentNames = aoComponents.Count == 0 ? "none" : string.Join(",", aoComponents.Select(c => c.Name));
                var gameplayLike = components.Any(c => c.Name is "Stats" or "Life" or "Buffs" or "Projectile");
                var kind = projectile ? "projectile" : "effect";
                var reactionText = reaction.Raw is byte raw ? $"0x{raw:X2}/{reaction.Masked}" : "NA";
                var friendlyText = reaction.Friendly?.ToString() ?? "NA";
                var fingerprint = $"{kind}|{metadata}|{aoMetadata}|reaction={reactionText}|friendly={friendlyText}|localRefs={localRefs}|awakeRefs={awakeRefs}|gameplayLike={gameplayLike}|components={componentNames}|aoComponents={aoComponentNames}";

                relevant++;
                if (reaction.Friendly == true) friendly++;
                else if (reaction.Friendly == false) nonFriendly++;
                else unknownReaction++;
                if (localRefs != "none") directLocalRefs++;

                if (fingerprints.TryGetValue(fingerprint, out var count))
                {
                    fingerprints[fingerprint] = count + 1;
                    continue;
                }
                fingerprints[fingerprint] = 1;
                Console.WriteLine($"OWNERSHIP_ENTITY kind={kind} entity=0x{entity:X} metadata={metadata} ao={aoMetadata} reaction={reactionText} friendly={friendlyText} localRefs=[{localRefs}] awakeRefs=[{awakeRefs}] gameplayLike={gameplayLike} components=[{componentNames}] aoComponents=[{aoComponentNames}]");
            }
            Thread.Sleep(2);
        }

        Console.WriteLine($"OWNERSHIP_AUDIT complete READ_ONLY relevant={relevant} uniqueFingerprints={fingerprints.Count} friendly={friendly} nonFriendly={nonFriendly} unknownReaction={unknownReaction} directLocalRefs={directLocalRefs}.");
        foreach (var pair in fingerprints.OrderByDescending(p => p.Value).Take(20))
            Console.WriteLine($"OWNERSHIP_FINGERPRINT count={pair.Value} {pair.Key}");
    }

    private static void RunGenericSkillVfxPulse(IntPtr h, long moduleBase, long areaInstance, long localPlayer, bool projectileParticlesOnly, bool localOwnershipOnly = false, bool allOwnedAoFamilies = false, bool selectedCombatFamiliesOnly = false)
    {
        const int AnimatedAoOffset = 0x350;
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        const long RendererWrapperRva = 0x468C538;
        const uint RendererActiveBit = 0x00000008;
        const uint RendererUnregisterBit = 0x00008000;
        var pulseDuration = TimeSpan.FromSeconds(25);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("GENERIC_VFX FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        var rendererWrapper = moduleBase + RendererWrapperRva;
        var rendererRuntime = Ptr(h, rendererWrapper + 0x08);
        if (!PlausiblePointer(rendererRuntime))
        {
            Console.WriteLine($"GENERIC_VFX FAIL reason=renderer runtime unavailable wrapper=0x{rendererWrapper:X}; no write performed.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        bool HasValidatedLocalOwner(long entity, bool projectile, out long ownerWrapper)
        {
            ownerWrapper = Ptr(h, entity + 0x30);
            if (!PlausiblePointer(ownerWrapper)) return false;
            var ownerOffset = projectile ? 0x80 : 0x28;
            return Ptr(h, ownerWrapper + ownerOffset) == localPlayer;
        }

        bool IsExcludedVisualMetadata(string metadata)
        {
            if (string.IsNullOrWhiteSpace(metadata)) return true;
            return metadata.Contains("/Terrain/", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("weather", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("/Environment", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("Hideout", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("Doodad", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("Ambient", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("Audio", StringComparison.OrdinalIgnoreCase) ||
                   metadata.Contains("Decoration", StringComparison.OrdinalIgnoreCase);
        }

        bool IsSkillEffectAo(string metadata) =>
            metadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase) &&
            !IsExcludedVisualMetadata(metadata);

        bool ContainsAny(string text, params string[] tokens) =>
            tokens.Any(token => text.Contains(token, StringComparison.OrdinalIgnoreCase));

        List<string> ClassifyCombatFamilies(string entityMetadata, string aoMetadata)
        {
            var combined = $"{entityMetadata}|{aoMetadata}";
            var families = new List<string>(4);
            if (entityMetadata.StartsWith("Metadata/Projectiles/", StringComparison.OrdinalIgnoreCase) ||
                ContainsAny(combined, "/projectile", "projectile.", "muzzle", "missile", "arrow", "bolt"))
                families.Add("Projectile");
            if (ContainsAny(combined, "trigger", "proc", "onhit", "on_hit", "oncrit", "on_crit", "onkill", "on_kill", "caston", "cast_on", "retaliat", "vividstag", "vivid_stampede"))
                families.Add("TriggeredEffect");
            if (ContainsAny(combined, "aoe", "areaeffect", "area_effect", "explosion", "explode", "impact", "blast", "nova", "shockwave", "detonat", "bomb", "burst"))
                families.Add("AOE/Explosion");
            if (ContainsAny(combined, "melee", "slash", "strike", "swing", "cleave", "stab", "sweep", "slam", "whirl", "lunge", "smash", "weaponwind", "spearfield"))
                families.Add("Melee");
            if (families.Count == 0) families.Add("Other");
            return families;
        }

        string ClassifyCombatFamily(string entityMetadata, string aoMetadata) =>
            ClassifyCombatFamilies(entityMetadata, aoMetadata).First();

        List<EffectTarget> ResolveLocalAttachments() => CollectLocalEffectTargets(h, localPlayer)
            .Where(t => PlausiblePointer(t.AnimatedRender))
            .Where(t => !IsExcludedVisualMetadata(t.Metadata))
            .Where(t => t.Metadata.StartsWith("Metadata/Characters/", StringComparison.OrdinalIgnoreCase) ||
                        t.Metadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase))
            .Where(t => !selectedCombatFamiliesOnly || ClassifyCombatFamily(t.Metadata, t.Metadata) != "Other")
            .ToList();

        bool TryResolveAnimatedAo(long entity, out long ao, out string aoMetadata, out List<ComponentInfo> aoComponents)
        {
            ao = 0;
            aoMetadata = string.Empty;
            aoComponents = new List<ComponentInfo>();
            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;
            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao)) return false;
            aoMetadata = ReadEntityMetadata(h, ao);
            if (!aoMetadata.StartsWith("Metadata/", StringComparison.Ordinal)) return false;
            aoComponents = EnumerateComponents(h, ao);
            return aoComponents.Count > 0;
        }

        bool TryResolveGenericProjectile(long entity, out string entityMetadata, out long ao, out string aoMetadata, out long animatedRender, out long particleEffects)
        {
            entityMetadata = ReadEntityMetadata(h, entity);
            ao = 0;
            aoMetadata = string.Empty;
            animatedRender = 0;
            particleEffects = 0;
            if (!entityMetadata.StartsWith("Metadata/Projectiles/", StringComparison.OrdinalIgnoreCase)) return false;
            if (!TryResolveAnimatedAo(entity, out ao, out aoMetadata, out var components)) return false;
            if (IsExcludedVisualMetadata(aoMetadata)) return false;
            var render = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            var particles = components.FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
            if (render is not null && PlausiblePointer(render.Address)) animatedRender = render.Address;
            if (particles is not null && PlausiblePointer(particles.Address)) particleEffects = particles.Address;
            return animatedRender != 0 || particleEffects != 0;
        }

        bool TryResolveGenericEffect(long entity, out string entityMetadata, out long ao, out string aoMetadata, out long animatedRender, out long particleEffects)
        {
            entityMetadata = ReadEntityMetadata(h, entity);
            ao = 0;
            aoMetadata = string.Empty;
            animatedRender = 0;
            particleEffects = 0;

            var looksLikeEffectEntity = entityMetadata.Equals("Metadata/Effects/Effect", StringComparison.Ordinal) ||
                                        (entityMetadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase) &&
                                         !IsExcludedVisualMetadata(entityMetadata));
            if (!looksLikeEffectEntity) return false;

            // V1/V2 defer Metadata/Effects/* entities that also carry gameplay state.
            // V3 can safely inspect their AO visual child only after exact LocalPlayer ownership is verified;
            // the gameplay components themselves are never modified here.
            if (!localOwnershipOnly && !entityMetadata.Equals("Metadata/Effects/Effect", StringComparison.Ordinal))
            {
                var entityComponents = EnumerateComponents(h, entity);
                if (entityComponents.Any(c =>
                        c.Name.Equals("Stats", StringComparison.Ordinal) ||
                        c.Name.Equals("Life", StringComparison.Ordinal) ||
                        c.Name.Equals("Buffs", StringComparison.Ordinal) ||
                        c.Name.Equals("Projectile", StringComparison.Ordinal)))
                    return false;
            }

            if (!TryResolveAnimatedAo(entity, out ao, out aoMetadata, out var components)) return false;
            if (!IsSkillEffectAo(aoMetadata)) return false;

            var render = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            var particles = components.FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
            if (render is not null && PlausiblePointer(render.Address)) animatedRender = render.Address;
            if (particles is not null && PlausiblePointer(particles.Address)) particleEffects = particles.Address;
            return animatedRender != 0 || particleEffects != 0;
        }

        bool TryResolveOwnedAoFallback(long entity, out string entityMetadata, out long ao, out string aoMetadata, out long animatedRender, out long particleEffects, out long ownerWrapper, out int ownerOffset)
        {
            entityMetadata = ReadEntityMetadata(h, entity);
            ao = 0;
            aoMetadata = string.Empty;
            animatedRender = 0;
            particleEffects = 0;
            ownerWrapper = 0;
            ownerOffset = 0;

            if (!allOwnedAoFamilies || entity == localPlayer) return false;
            if (!entityMetadata.StartsWith("Metadata/", StringComparison.Ordinal)) return false;
            if (entityMetadata.StartsWith("Metadata/Projectiles/", StringComparison.OrdinalIgnoreCase) ||
                entityMetadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase)) return false;

            ownerWrapper = Ptr(h, entity + 0x30);
            if (!PlausiblePointer(ownerWrapper)) return false;
            if (Ptr(h, ownerWrapper + 0x28) == localPlayer) ownerOffset = 0x28;
            else if (Ptr(h, ownerWrapper + 0x80) == localPlayer) ownerOffset = 0x80;
            else return false;

            if (!TryResolveAnimatedAo(entity, out ao, out aoMetadata, out var components)) return false;
            if (!IsSkillEffectAo(aoMetadata)) return false;

            var render = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            var particles = components.FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
            if (render is not null && PlausiblePointer(render.Address)) animatedRender = render.Address;
            if (particles is not null && PlausiblePointer(particles.Address)) particleEffects = particles.Address;
            return animatedRender != 0 || particleEffects != 0;
        }

        uint? ReadUInt32(long address)
        {
            var bytes = ReadBytes(h, address, 4);
            return bytes is null ? null : BitConverter.ToUInt32(bytes, 0);
        }

        ulong? ReadUInt64(long address)
        {
            var bytes = ReadBytes(h, address, 8);
            return bytes is null ? null : BitConverter.ToUInt64(bytes, 0);
        }

        bool WriteUInt32(long address, uint value)
        {
            var bytes = BitConverter.GetBytes(value);
            return WriteProcessMemory(h, new IntPtr(address), bytes, (UIntPtr)bytes.Length, out var written) &&
                   written.ToUInt64() == (ulong)bytes.Length;
        }

        HashSet<ulong> CollectParticleHandles(long component)
        {
            var result = new HashSet<ulong>();
            if (!PlausiblePointer(component)) return result;

            void ScanGroup(int beginOffset, int endOffset, int entryStride, int objectOffset)
            {
                var begin = Ptr(h, component + beginOffset);
                var end = Ptr(h, component + endOffset);
                if (!PlausiblePointer(begin) || !PlausiblePointer(end) || end < begin) return;
                var bytes = end - begin;
                if (bytes == 0 || bytes % entryStride != 0) return;
                var entryCount = bytes / entryStride;
                if (entryCount is <= 0 or > 256) return;

                for (long i = 0; i < entryCount; i++)
                {
                    var entry = begin + i * entryStride;
                    var resourceObject = Ptr(h, entry + objectOffset);
                    if (!PlausiblePointer(resourceObject)) continue;
                    var handleBegin = Ptr(h, resourceObject + 0x08);
                    var handleEnd = Ptr(h, resourceObject + 0x10);
                    if (!PlausiblePointer(handleBegin) || !PlausiblePointer(handleEnd) || handleEnd < handleBegin) continue;
                    var handleBytes = handleEnd - handleBegin;
                    if (handleBytes == 0 || handleBytes % 0x18 != 0) continue;
                    var handleCount = handleBytes / 0x18;
                    if (handleCount is <= 0 or > 1024) continue;

                    for (long j = 0; j < handleCount; j++)
                    {
                        var handle = ReadUInt64(handleBegin + j * 0x18 + 0x08);
                        if (handle is > 0) result.Add(handle.Value);
                    }
                }
            }

            // Exact ParticleEffects vectors traversed by the game's StopEmittingParticles path.
            ScanGroup(0x18, 0x20, 0x20, 0x10);
            ScanGroup(0x30, 0x38, 0x28, 0x10);
            ScanGroup(0x48, 0x50, 0x28, 0x10);
            ScanGroup(0x60, 0x68, 0x18, 0x08);
            ScanGroup(0x78, 0x80, 0x28, 0x18);
            ScanGroup(0x90, 0x98, 0x28, 0x18);
            return result;
        }

        bool TryResolveRendererSlot(ulong handle, out long slot, out uint flags)
        {
            slot = 0;
            flags = 0;
            var typeIndex = (int)(handle & 0x0F) - 1;
            if (typeIndex is < 0 or >= 8) return false;
            var generation = (uint)(handle >> 36);
            var handleIndex = (handle >> 8) & 0x0FFFFFFFUL;
            var pool = rendererRuntime + 0x60A0 + typeIndex * 0x1148L;
            var mapBegin = Ptr(h, pool + 0x420);
            var mapEnd = Ptr(h, pool + 0x428);
            if (!PlausiblePointer(mapBegin) || !PlausiblePointer(mapEnd) || mapEnd < mapBegin) return false;
            var mapBytes = mapEnd - mapBegin;
            if ((mapBytes & 3) != 0 || handleIndex >= (ulong)(mapBytes / 4)) return false;
            var slotIndex = ReadUInt32(mapBegin + (long)handleIndex * 4);
            if (slotIndex is null) return false;
            if (!TryReadLong(h, pool + 0x650, out var slotCount) || slotCount <= 0 || slotCount > 1_000_000 || slotIndex.Value >= (ulong)slotCount) return false;
            var generations = Ptr(h, pool + 0x08);
            var slots = Ptr(h, pool + 0x640);
            if (!PlausiblePointer(generations) || !PlausiblePointer(slots)) return false;
            var expectedGeneration = ReadUInt32(generations + (long)slotIndex.Value * 8 + 4);
            if (expectedGeneration is null || expectedGeneration.Value != generation) return false;
            slot = slots + (long)slotIndex.Value * 0x110;
            var currentFlags = ReadUInt32(slot + 0x90);
            if (currentFlags is null) return false;
            flags = currentFlags.Value;
            return true;
        }

        var initialEntities = CollectCurrent();
        var initialLocalTargets = ResolveLocalAttachments();
        if (initialEntities.Count == 0)
        {
            Console.WriteLine("GENERIC_VFX FAIL reason=validated entity map became empty; no write performed.");
            return;
        }

        var trackedLocal = new Dictionary<long, (long Entity, string Metadata, bool OriginalBit)>();
        var trackedProjectile = new Dictionary<long, (long Entity, long Ao, string AoMetadata, bool OriginalBit)>();
        var trackedEffect = new Dictionary<long, (long Entity, long Ao, string AoMetadata, bool OriginalBit)>();
        var trackedRenderer = new Dictionary<ulong, (long Slot, bool OriginalUnregisterBit)>();
        var seenProjectiles = new HashSet<long>();
        var seenEffects = new HashSet<long>();
        var seenOwnedFallback = new HashSet<long>();
        var discoveredProjectileAos = new HashSet<string>(StringComparer.Ordinal);
        var discoveredEffectAos = new HashSet<string>(StringComparer.Ordinal);
        var discoveredOwnedFallbackAos = new HashSet<string>(StringComparer.Ordinal);
        var deferredOwnerCandidates = new HashSet<string>(StringComparer.Ordinal);
        var deferredCategoryCandidates = new HashSet<string>(StringComparer.Ordinal);
        var selectedFamilyCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var localWrites = 0;
        var projectileWrites = 0;
        var effectAnimatedWrites = 0;
        var rendererWrites = 0;
        var ownerAcceptedProjectiles = 0;
        var ownerAcceptedEffects = 0;
        var ownerAcceptedFallback = 0;

        void CountSelectedFamily(string family)
        {
            if (!selectedCombatFamiliesOnly || family == "Other") return;
            selectedFamilyCounts[family] = selectedFamilyCounts.TryGetValue(family, out var count) ? count + 1 : 1;
        }

        void CountSelectedFamilies(string entityMetadata, string aoMetadata)
        {
            foreach (var family in ClassifyCombatFamilies(entityMetadata, aoMetadata))
                CountSelectedFamily(family);
        }

        string SelectedFamilySummary() => selectedFamilyCounts.Count == 0
            ? "none"
            : string.Join(",", selectedFamilyCounts.OrderBy(p => p.Key, StringComparer.Ordinal).Select(p => $"{p.Key}:{p.Value}"));

        int ApplyLocalAttachments()
        {
            var writes = 0;
            foreach (var target in ResolveLocalAttachments())
            {
                var address = target.AnimatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) continue;
                if (!trackedLocal.ContainsKey(target.AnimatedRender))
                {
                    trackedLocal[target.AnimatedRender] = (target.Entity, target.Metadata, (current.Value & DisableEffectsBit) != 0);
                    CountSelectedFamilies(target.Metadata, target.Metadata);
                }
                var desired = (byte)(current.Value | DisableEffectsBit);
                if (desired == current.Value) continue;
                if (WriteByte(h, address, desired) && ReadByte(h, address) is byte verify && (verify & DisableEffectsBit) != 0)
                {
                    localWrites++;
                    writes++;
                }
            }
            return writes;
        }

        int ApplyProjectile(long entity)
        {
            if (!TryResolveGenericProjectile(entity, out var entityMetadata, out var ao, out var aoMetadata, out var animatedRender, out var particleEffects)) return 0;
            long ownerWrapper = 0;
            if (localOwnershipOnly && !HasValidatedLocalOwner(entity, projectile: true, out ownerWrapper))
            {
                var deferKey = $"projectile|{entityMetadata}|{aoMetadata}";
                if (deferredOwnerCandidates.Add(deferKey))
                    Console.WriteLine($"GENERIC_VFX_OWNER_UNKNOWN kind=projectile entityMetadata={entityMetadata} aoMetadata={aoMetadata} action=preserve-visible");
                return 0;
            }

            var isNewProjectile = seenProjectiles.Add(entity);
            if (localOwnershipOnly && isNewProjectile) ownerAcceptedProjectiles++;
            if (isNewProjectile) CountSelectedFamilies(entityMetadata, aoMetadata);
            if (discoveredProjectileAos.Add(aoMetadata))
                Console.WriteLine($"GENERIC_VFX_DISCOVER kind=projectile entityMetadata={entityMetadata} aoMetadata={aoMetadata} strategy={(projectileParticlesOnly ? "particle-unregister-only" : "animated-disable")} owner={(localOwnershipOnly ? $"local wrapper=0x{ownerWrapper:X} via=+0x30/+0x80" : "unfiltered")}");

            if (projectileParticlesOnly)
            {
                if (!PlausiblePointer(particleEffects)) return 0;
                var writes = 0;
                foreach (var handle in CollectParticleHandles(particleEffects))
                {
                    if (!TryResolveRendererSlot(handle, out var slot, out var flags)) continue;
                    if ((flags & RendererActiveBit) == 0) continue;
                    if (!trackedRenderer.ContainsKey(handle))
                        trackedRenderer[handle] = (slot, (flags & RendererUnregisterBit) != 0);
                    var desired = flags | RendererUnregisterBit;
                    if (desired == flags) continue;
                    if (!WriteUInt32(slot + 0x90, desired)) continue;
                    var verify = ReadUInt32(slot + 0x90);
                    if (verify is uint verified && (verified & RendererUnregisterBit) != 0)
                    {
                        projectileWrites++;
                        rendererWrites++;
                        writes++;
                    }
                }
                return writes;
            }

            if (!PlausiblePointer(animatedRender)) return 0;
            var address = animatedRender + DisableEffectsFlagOffset;
            var current = ReadByte(h, address);
            if (current is null) return 0;
            if (!trackedProjectile.ContainsKey(animatedRender))
                trackedProjectile[animatedRender] = (entity, ao, aoMetadata, (current.Value & DisableEffectsBit) != 0);
            var desiredRender = (byte)(current.Value | DisableEffectsBit);
            if (desiredRender == current.Value) return 0;
            if (!WriteByte(h, address, desiredRender) || ReadByte(h, address) is not byte verifyRender || (verifyRender & DisableEffectsBit) == 0) return 0;
            projectileWrites++;
            return 1;
        }

        int ApplyEffect(long entity)
        {
            if (!TryResolveGenericEffect(entity, out var entityMetadata, out var ao, out var aoMetadata, out var animatedRender, out var particleEffects)) return 0;
            long ownerWrapper = 0;
            if (localOwnershipOnly && !HasValidatedLocalOwner(entity, projectile: false, out ownerWrapper))
            {
                var deferKey = $"effect|{entityMetadata}|{aoMetadata}";
                if (deferredOwnerCandidates.Add(deferKey))
                    Console.WriteLine($"GENERIC_VFX_OWNER_UNKNOWN kind=effect entityMetadata={entityMetadata} aoMetadata={aoMetadata} action=preserve-visible");
                return 0;
            }

            var combatFamily = ClassifyCombatFamily(entityMetadata, aoMetadata);
            if (selectedCombatFamiliesOnly && combatFamily == "Other")
            {
                var categoryKey = $"effect|{entityMetadata}|{aoMetadata}";
                if (deferredCategoryCandidates.Add(categoryKey))
                    Console.WriteLine($"GENERIC_VFX_CATEGORY_SKIP kind=effect entityMetadata={entityMetadata} aoMetadata={aoMetadata} action=preserve-visible");
                return 0;
            }

            var isNewEffect = seenEffects.Add(entity);
            if (localOwnershipOnly && isNewEffect) ownerAcceptedEffects++;
            if (isNewEffect) CountSelectedFamilies(entityMetadata, aoMetadata);
            if (discoveredEffectAos.Add(aoMetadata))
                Console.WriteLine($"GENERIC_VFX_DISCOVER kind=effect entityMetadata={entityMetadata} aoMetadata={aoMetadata} animated={(animatedRender != 0)} particles={(particleEffects != 0)} owner={(localOwnershipOnly ? $"local wrapper=0x{ownerWrapper:X} via=+0x30/+0x28" : "unfiltered")}");

            var writes = 0;
            if (PlausiblePointer(animatedRender))
            {
                var address = animatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is byte currentByte)
                {
                    if (!trackedEffect.ContainsKey(animatedRender))
                        trackedEffect[animatedRender] = (entity, ao, aoMetadata, (currentByte & DisableEffectsBit) != 0);
                    var desired = (byte)(currentByte | DisableEffectsBit);
                    if (desired != currentByte && WriteByte(h, address, desired) &&
                        ReadByte(h, address) is byte verify && (verify & DisableEffectsBit) != 0)
                    {
                        effectAnimatedWrites++;
                        writes++;
                    }
                }
            }

            if (PlausiblePointer(particleEffects))
            {
                foreach (var handle in CollectParticleHandles(particleEffects))
                {
                    if (!TryResolveRendererSlot(handle, out var slot, out var flags)) continue;
                    if ((flags & RendererActiveBit) == 0) continue;
                    if (!trackedRenderer.ContainsKey(handle))
                        trackedRenderer[handle] = (slot, (flags & RendererUnregisterBit) != 0);
                    var desired = flags | RendererUnregisterBit;
                    if (desired == flags) continue;
                    if (!WriteUInt32(slot + 0x90, desired)) continue;
                    var verify = ReadUInt32(slot + 0x90);
                    if (verify is uint verified && (verified & RendererUnregisterBit) != 0)
                    {
                        rendererWrites++;
                        writes++;
                    }
                }
            }
            return writes;
        }

        int ApplyOwnedAoFallback(long entity)
        {
            if (!TryResolveOwnedAoFallback(entity, out var entityMetadata, out var ao, out var aoMetadata, out var animatedRender, out var particleEffects, out var ownerWrapper, out var ownerOffset)) return 0;

            var combatFamily = ClassifyCombatFamily(entityMetadata, aoMetadata);
            if (selectedCombatFamiliesOnly && combatFamily == "Other")
            {
                var categoryKey = $"owned-fallback|{entityMetadata}|{aoMetadata}";
                if (deferredCategoryCandidates.Add(categoryKey))
                    Console.WriteLine($"GENERIC_VFX_CATEGORY_SKIP kind=owned-fallback entityMetadata={entityMetadata} aoMetadata={aoMetadata} action=preserve-visible");
                return 0;
            }

            var isNew = seenOwnedFallback.Add(entity);
            if (isNew) ownerAcceptedFallback++;
            if (isNew) CountSelectedFamilies(entityMetadata, aoMetadata);
            if (discoveredOwnedFallbackAos.Add(aoMetadata))
                Console.WriteLine($"GENERIC_VFX_DISCOVER kind=owned-fallback entityMetadata={entityMetadata} aoMetadata={aoMetadata} animated={(animatedRender != 0)} particles={(particleEffects != 0)} owner=local wrapper=0x{ownerWrapper:X} via=+0x30/+0x{ownerOffset:X}");

            var writes = 0;
            if (PlausiblePointer(animatedRender))
            {
                var address = animatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is byte currentByte)
                {
                    if (!trackedEffect.ContainsKey(animatedRender))
                        trackedEffect[animatedRender] = (entity, ao, aoMetadata, (currentByte & DisableEffectsBit) != 0);
                    var desired = (byte)(currentByte | DisableEffectsBit);
                    if (desired != currentByte && WriteByte(h, address, desired) &&
                        ReadByte(h, address) is byte verify && (verify & DisableEffectsBit) != 0)
                    {
                        effectAnimatedWrites++;
                        writes++;
                    }
                }
            }

            if (PlausiblePointer(particleEffects))
            {
                foreach (var handle in CollectParticleHandles(particleEffects))
                {
                    if (!TryResolveRendererSlot(handle, out var slot, out var flags)) continue;
                    if ((flags & RendererActiveBit) == 0) continue;
                    if (!trackedRenderer.ContainsKey(handle))
                        trackedRenderer[handle] = (slot, (flags & RendererUnregisterBit) != 0);
                    var desired = flags | RendererUnregisterBit;
                    if (desired == flags) continue;
                    if (!WriteUInt32(slot + 0x90, desired)) continue;
                    var verify = ReadUInt32(slot + 0x90);
                    if (verify is uint verified && (verified & RendererUnregisterBit) != 0)
                    {
                        rendererWrites++;
                        writes++;
                    }
                }
            }
            return writes;
        }

        void RestoreAll()
        {
            var liveLocal = ResolveLocalAttachments().ToDictionary(t => t.AnimatedRender);
            var localRestored = 0;
            var localExpired = 0;
            foreach (var pair in trackedLocal)
            {
                if (!liveLocal.TryGetValue(pair.Key, out var live) || live.Entity != pair.Value.Entity || !string.Equals(live.Metadata, pair.Value.Metadata, StringComparison.Ordinal))
                {
                    localExpired++;
                    continue;
                }
                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { localExpired++; continue; }
                var desired = pair.Value.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired)) localRestored++;
            }
            Console.WriteLine($"GENERIC_VFX_RESTORE local restored={localRestored} expired={localExpired} tracked={trackedLocal.Count}");

            var currentEntities = CollectCurrent();
            var projectileRestored = 0;
            var projectileExpired = 0;
            foreach (var pair in trackedProjectile)
            {
                var snapshot = pair.Value;
                var found = false;
                foreach (var entity in currentEntities)
                {
                    if (!TryResolveGenericProjectile(entity, out _, out var ao, out var aoMetadata, out var render, out _)) continue;
                    if (render != pair.Key || entity != snapshot.Entity || ao != snapshot.Ao || !string.Equals(aoMetadata, snapshot.AoMetadata, StringComparison.Ordinal)) continue;
                    found = true;
                    break;
                }
                if (!found) { projectileExpired++; continue; }
                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { projectileExpired++; continue; }
                var desired = snapshot.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired)) projectileRestored++;
            }
            Console.WriteLine($"GENERIC_VFX_RESTORE projectile restored={projectileRestored} expired={projectileExpired} tracked={trackedProjectile.Count}");

            var effectRestored = 0;
            var effectExpired = 0;
            foreach (var pair in trackedEffect)
            {
                var snapshot = pair.Value;
                var found = false;
                foreach (var entity in currentEntities)
                {
                    long ao;
                    string aoMetadata;
                    long render;
                    var resolved = TryResolveGenericEffect(entity, out _, out ao, out aoMetadata, out render, out _);
                    if (!resolved && allOwnedAoFamilies)
                        resolved = TryResolveOwnedAoFallback(entity, out _, out ao, out aoMetadata, out render, out _, out _, out _);
                    if (!resolved) continue;
                    if (render != pair.Key || entity != snapshot.Entity || ao != snapshot.Ao || !string.Equals(aoMetadata, snapshot.AoMetadata, StringComparison.Ordinal)) continue;
                    found = true;
                    break;
                }
                if (!found) { effectExpired++; continue; }
                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { effectExpired++; continue; }
                var desired = snapshot.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired)) effectRestored++;
            }
            Console.WriteLine($"GENERIC_VFX_RESTORE effect restored={effectRestored} expired={effectExpired} tracked={trackedEffect.Count}");

            var rendererRestored = 0;
            var rendererExpired = 0;
            foreach (var pair in trackedRenderer)
            {
                if (!TryResolveRendererSlot(pair.Key, out var slot, out var flags) || slot != pair.Value.Slot)
                {
                    rendererExpired++;
                    continue;
                }
                var desired = pair.Value.OriginalUnregisterBit ? flags | RendererUnregisterBit : flags & ~RendererUnregisterBit;
                if (desired == flags || (WriteUInt32(slot + 0x90, desired) && ReadUInt32(slot + 0x90) == desired)) rendererRestored++;
            }
            Console.WriteLine($"GENERIC_VFX_RESTORE renderer restored={rendererRestored} expired={rendererExpired} tracked={trackedRenderer.Count}");
            Console.Beep(850, 100);
        }

        var genericVersion = selectedCombatFamiliesOnly ? "V5" : allOwnedAoFamilies ? "V4" : localOwnershipOnly ? "V3" : projectileParticlesOnly ? "V2" : "V1";
        var ownershipStrategy = selectedCombatFamiliesOnly ? "exact-local-owner-selected-combat-families" : allOwnedAoFamilies ? "exact-local-owner-all-effect-aos" : localOwnershipOnly ? "exact-local-owner-only" : "unfiltered";
        Console.WriteLine($"GENERIC_VFX READY version={genericVersion} areaMap=+0x{entityMapOffset:X} metadataHits={metadataHits} rendererRuntime=0x{rendererRuntime:X} duration={pulseDuration.TotalSeconds:0}s initialEntities={initialEntities.Count} localAttachmentTargets={initialLocalTargets.Count} projectileStrategy={(projectileParticlesOnly ? "particle-unregister-only" : "animated-disable")} ownershipStrategy={ownershipStrategy}.");
        Console.WriteLine(selectedCombatFamiliesOnly
            ? "HIGH BEEP = FIRE NOW. V5 suppresses only validated LocalPlayer-owned TriggeredEffect, AOE/Explosion, Melee, and Projectile visuals. Projectile uses particle-unregister-only. Other families, unknown owners, enemy/environment effects, and gameplay components remain visible/untouched."
            : allOwnedAoFamilies
                ? "HIGH BEEP = FIRE NOW. V4 suppresses all validated LocalPlayer-owned Effect AOs across entity families. Projectiles use full AnimatedRender disable. Unknown/non-local owner and non-Effect AOs remain visible. Gameplay components are never modified."
                : localOwnershipOnly
                ? "HIGH BEEP = FIRE NOW. V3 suppresses only exact LocalPlayer-owned visuals: projectile owner entity+0x30/wrapper+0x80, effect/ground owner entity+0x30/wrapper+0x28. Unknown/non-local owner is preserved visible. Gameplay components are never modified."
                : projectileParticlesOnly
                    ? "HIGH BEEP = FIRE NOW. V2 keeps projectile AnimatedRender alive and unregisters only validated ParticleEffects handles; pure transient skill Effect wrappers still use AnimatedRender suppression + particle unregister. Gameplay-like Effects with Stats/Life/Buffs are deferred."
                    : "HIGH BEEP = FIRE NOW. Resolver is metadata-generic: local attachments + all Metadata/Projectiles/* AO visuals + transient skill Effect AO visuals/particles. Environment/weather/hideout/terrain candidates are excluded.");
        Console.Beep(1900, 320);

        try
        {
            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var writesNow = ApplyLocalAttachments();
                var currentEntities = CollectCurrent();
                foreach (var entity in currentEntities)
                {
                    writesNow += ApplyProjectile(entity);
                    writesNow += ApplyEffect(entity);
                    if (allOwnedAoFamilies) writesNow += ApplyOwnedAoFallback(entity);
                }

                if (DateTime.UtcNow >= nextStatus)
                {
                    Console.WriteLine($"GENERIC_VFX_STATUS version={genericVersion} writesNow={writesNow} localWrites={localWrites} projectiles={seenProjectiles.Count} projectileWrites={projectileWrites} effects={seenEffects.Count} ownedFallback={seenOwnedFallback.Count} effectAnimatedWrites={effectAnimatedWrites} rendererWrites={rendererWrites} projectileAos={discoveredProjectileAos.Count} effectAos={discoveredEffectAos.Count} fallbackAos={discoveredOwnedFallbackAos.Count} ownerAcceptedProjectiles={ownerAcceptedProjectiles} ownerAcceptedEffects={ownerAcceptedEffects} ownerAcceptedFallback={ownerAcceptedFallback} ownerUnknownFamilies={deferredOwnerCandidates.Count} categorySkips={deferredCategoryCandidates.Count} selectedFamilies=[{SelectedFamilySummary()}]");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(2);
            }
        }
        finally
        {
            RestoreAll();
            Console.WriteLine($"GENERIC_VFX complete version={genericVersion} localWrites={localWrites} projectiles={seenProjectiles.Count} projectileWrites={projectileWrites} effects={seenEffects.Count} ownedFallback={seenOwnedFallback.Count} effectAnimatedWrites={effectAnimatedWrites} rendererWrites={rendererWrites} uniqueProjectileAos={discoveredProjectileAos.Count} uniqueEffectAos={discoveredEffectAos.Count} uniqueFallbackAos={discoveredOwnedFallbackAos.Count} ownerAcceptedProjectiles={ownerAcceptedProjectiles} ownerAcceptedEffects={ownerAcceptedEffects} ownerAcceptedFallback={ownerAcceptedFallback} ownerUnknownFamilies={deferredOwnerCandidates.Count} categorySkips={deferredCategoryCandidates.Count} selectedFamilies=[{SelectedFamilySummary()}].");
        }
    }

    private static void RunExplosionParticleUnregisterPulse(IntPtr h, long moduleBase, long areaInstance)
    {
        const string TargetAoMetadata = "Metadata/Effects/Spells/crossbow_incendiary/explosion.ao";
        const int AnimatedAoOffset = 0x350;
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        const long RendererWrapperRva = 0x468C538;
        const uint RendererActiveBit = 0x00000008;
        const uint RendererUnregisterBit = 0x00008000;
        var validationTimeout = TimeSpan.FromSeconds(30);
        var pulseDuration = TimeSpan.FromSeconds(15);

        if (!TryResolveAreaEntityMap(h, areaInstance, out var entityMapOffset, out _, out var declaredSize, out var metadataHits))
        {
            Console.WriteLine("EXPLOSION_PARTICLE_PULSE FAIL reason=AreaInstance entity map not validated; no write performed.");
            return;
        }

        var rendererWrapper = moduleBase + RendererWrapperRva;
        var rendererRuntime = Ptr(h, rendererWrapper + 0x08);
        if (!PlausiblePointer(rendererRuntime))
        {
            Console.WriteLine($"EXPLOSION_PARTICLE_PULSE FAIL reason=renderer runtime unavailable wrapper=0x{rendererWrapper:X}; no write performed.");
            return;
        }

        HashSet<long> CollectCurrent()
        {
            var head = Ptr(h, areaInstance + entityMapOffset);
            if (!PlausiblePointer(head)) return new HashSet<long>();
            return CollectEntityPointersFromTree(h, head, Math.Min(12000, Math.Max(512, declaredSize + 256)));
        }

        bool TryResolveExplosion(long entity, out long ao, out long animatedRender, out long particleEffects)
        {
            ao = 0;
            animatedRender = 0;
            particleEffects = 0;
            if (!ReadEntityMetadata(h, entity).Equals("Metadata/Effects/Effect", StringComparison.Ordinal)) return false;

            var animated = EnumerateComponents(h, entity)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return false;

            ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao) || !ReadEntityMetadata(h, ao).Equals(TargetAoMetadata, StringComparison.Ordinal)) return false;

            var components = EnumerateComponents(h, ao);
            var render = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
            var particles = components.FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
            if (render is null || particles is null || !PlausiblePointer(render.Address) || !PlausiblePointer(particles.Address)) return false;
            animatedRender = render.Address;
            particleEffects = particles.Address;
            return true;
        }

        uint? ReadUInt32(long address)
        {
            var bytes = ReadBytes(h, address, 4);
            return bytes is null ? null : BitConverter.ToUInt32(bytes, 0);
        }

        ulong? ReadUInt64(long address)
        {
            var bytes = ReadBytes(h, address, 8);
            return bytes is null ? null : BitConverter.ToUInt64(bytes, 0);
        }

        bool WriteUInt32(long address, uint value)
        {
            var bytes = BitConverter.GetBytes(value);
            return WriteProcessMemory(h, new IntPtr(address), bytes, (UIntPtr)bytes.Length, out var written) &&
                   written.ToUInt64() == (ulong)bytes.Length;
        }

        HashSet<ulong> CollectParticleHandles(long component)
        {
            var result = new HashSet<ulong>();

            void ScanGroup(int beginOffset, int endOffset, int entryStride, int objectOffset)
            {
                var begin = Ptr(h, component + beginOffset);
                var end = Ptr(h, component + endOffset);
                if (!PlausiblePointer(begin) || !PlausiblePointer(end) || end < begin) return;
                var bytes = end - begin;
                if (bytes == 0 || bytes % entryStride != 0) return;
                var entryCount = bytes / entryStride;
                if (entryCount is <= 0 or > 256) return;

                for (long i = 0; i < entryCount; i++)
                {
                    var entry = begin + i * entryStride;
                    var resourceObject = Ptr(h, entry + objectOffset);
                    if (!PlausiblePointer(resourceObject)) continue;

                    var handleBegin = Ptr(h, resourceObject + 0x08);
                    var handleEnd = Ptr(h, resourceObject + 0x10);
                    if (!PlausiblePointer(handleBegin) || !PlausiblePointer(handleEnd) || handleEnd < handleBegin) continue;
                    var handleBytes = handleEnd - handleBegin;
                    if (handleBytes == 0 || handleBytes % 0x18 != 0) continue;
                    var handleCount = handleBytes / 0x18;
                    if (handleCount is <= 0 or > 1024) continue;

                    for (long j = 0; j < handleCount; j++)
                    {
                        var handle = ReadUInt64(handleBegin + j * 0x18 + 0x08);
                        if (handle is > 0) result.Add(handle.Value);
                    }
                }
            }

            // These six vectors are the exact ParticleEffects groups traversed by PoE2's
            // StopEmittingParticles implementation (0x141893A20 -> 0x1418BAC10).
            ScanGroup(0x18, 0x20, 0x20, 0x10);
            ScanGroup(0x30, 0x38, 0x28, 0x10);
            ScanGroup(0x48, 0x50, 0x28, 0x10);
            ScanGroup(0x60, 0x68, 0x18, 0x08);
            ScanGroup(0x78, 0x80, 0x28, 0x18);
            ScanGroup(0x90, 0x98, 0x28, 0x18);
            return result;
        }

        bool TryResolveRendererSlot(ulong handle, out long slot, out uint flags)
        {
            slot = 0;
            flags = 0;
            var typeIndex = (int)(handle & 0x0F) - 1;
            if (typeIndex is < 0 or >= 8) return false;

            var generation = (uint)(handle >> 36);
            var handleIndex = (handle >> 8) & 0x0FFFFFFFUL;
            var pool = rendererRuntime + 0x60A0 + typeIndex * 0x1148L;

            var mapBegin = Ptr(h, pool + 0x420);
            var mapEnd = Ptr(h, pool + 0x428);
            if (!PlausiblePointer(mapBegin) || !PlausiblePointer(mapEnd) || mapEnd < mapBegin) return false;
            var mapBytes = mapEnd - mapBegin;
            if ((mapBytes & 3) != 0 || handleIndex >= (ulong)(mapBytes / 4)) return false;

            var slotIndex = ReadUInt32(mapBegin + (long)handleIndex * 4);
            if (slotIndex is null) return false;
            if (!TryReadLong(h, pool + 0x650, out var slotCount) || slotCount <= 0 || slotCount > 1_000_000 || slotIndex.Value >= (ulong)slotCount) return false;

            var generations = Ptr(h, pool + 0x08);
            var slots = Ptr(h, pool + 0x640);
            if (!PlausiblePointer(generations) || !PlausiblePointer(slots)) return false;

            var expectedGeneration = ReadUInt32(generations + (long)slotIndex.Value * 8 + 4);
            if (expectedGeneration is null || expectedGeneration.Value != generation) return false;

            slot = slots + (long)slotIndex.Value * 0x110;
            var currentFlags = ReadUInt32(slot + 0x90);
            if (currentFlags is null) return false;
            flags = currentFlags.Value;
            return true;
        }

        var baselineEntities = CollectCurrent();
        if (baselineEntities.Count == 0)
        {
            Console.WriteLine("EXPLOSION_PARTICLE_PULSE FAIL reason=validated entity map became empty; no write performed.");
            return;
        }

        Console.WriteLine($"EXPLOSION_PARTICLE_PULSE VALIDATE areaMap=+0x{entityMapOffset:X} rendererRuntime=0x{rendererRuntime:X} target={TargetAoMetadata} READ_ONLY_FIRST_SHOT.");
        Console.WriteLine("FIRST HIGH BEEP = fire ONE shot for read-only renderer-handle validation.");
        Console.Beep(1600, 220);

        long validationEntity = 0;
        long validationAo = 0;
        long validationParticles = 0;
        HashSet<ulong>? validationHandles = null;
        var validationEnd = DateTime.UtcNow + validationTimeout;
        while (DateTime.UtcNow < validationEnd && validationHandles is null)
        {
            var current = CollectCurrent();
            foreach (var entity in current)
            {
                // Retry the same live entity on every sample. An Effect entity can appear in the
                // Area map a few milliseconds before its Animated AO / ParticleEffects handles
                // are fully populated; treating the first sighting as final can miss the shot.
                if (!TryResolveExplosion(entity, out var ao, out _, out var particleEffects)) continue;
                var handles = CollectParticleHandles(particleEffects);
                if (handles.Count == 0) continue;
                validationEntity = entity;
                validationAo = ao;
                validationParticles = particleEffects;
                validationHandles = handles;
                break;
            }
            Thread.Sleep(2);
        }

        if (validationHandles is null)
        {
            Console.WriteLine("EXPLOSION_PARTICLE_PULSE FAIL reason=no explosion particle handles captured during validation; no write performed.");
            return;
        }

        var validHandles = new List<(ulong Handle, long Slot, uint Flags)>();
        foreach (var handle in validationHandles)
        {
            if (TryResolveRendererSlot(handle, out var slot, out var flags))
                validHandles.Add((handle, slot, flags));
        }

        Console.WriteLine($"EXPLOSION_PARTICLE_VALIDATE entity=0x{validationEntity:X} ao=0x{validationAo:X} ParticleEffects=0x{validationParticles:X} handles={validationHandles.Count} rendererValidated={validHandles.Count}");
        foreach (var x in validHandles.Take(16))
            Console.WriteLine($"  HANDLE=0x{x.Handle:X16} slot=0x{x.Slot:X} flags=0x{x.Flags:X8} activeBit={((x.Flags & RendererActiveBit) != 0)} unregisterBit={((x.Flags & RendererUnregisterBit) != 0)}");

        var eligible = validHandles.Count(x => (x.Flags & RendererActiveBit) != 0);
        if (validHandles.Count == 0 || eligible == 0)
        {
            Console.WriteLine("EXPLOSION_PARTICLE_PULSE FAIL reason=renderer handle validation produced no active eligible slots; no write performed.");
            return;
        }

        Console.WriteLine($"EXPLOSION_PARTICLE_VALIDATE PASS eligible={eligible}. SECOND HIGH BEEP = pulse armed; fire repeatedly now.");
        Console.Beep(1850, 260);

        var trackedRenderFlags = new Dictionary<ulong, (long Slot, bool OriginalUnregisterBit)>();
        var trackedAnimated = new Dictionary<long, (long Entity, long Ao, bool OriginalBit)>();
        var totalRendererWrites = 0;
        var totalAnimatedWrites = 0;
        var seenPulseEntities = new HashSet<long> { validationEntity };

        int ApplyToExplosion(long entity)
        {
            if (!TryResolveExplosion(entity, out var ao, out var animatedRender, out var particleEffects)) return 0;
            var writes = 0;

            var renderFlagAddress = animatedRender + DisableEffectsFlagOffset;
            var renderFlag = ReadByte(h, renderFlagAddress);
            if (renderFlag is byte currentRenderFlag)
            {
                if (!trackedAnimated.ContainsKey(animatedRender))
                    trackedAnimated[animatedRender] = (entity, ao, (currentRenderFlag & DisableEffectsBit) != 0);
                var desiredRenderFlag = (byte)(currentRenderFlag | DisableEffectsBit);
                if (desiredRenderFlag != currentRenderFlag && WriteByte(h, renderFlagAddress, desiredRenderFlag) &&
                    (ReadByte(h, renderFlagAddress) is byte verifyRender && (verifyRender & DisableEffectsBit) != 0))
                {
                    totalAnimatedWrites++;
                    writes++;
                }
            }

            foreach (var handle in CollectParticleHandles(particleEffects))
            {
                if (!TryResolveRendererSlot(handle, out var slot, out var flags)) continue;
                if ((flags & RendererActiveBit) == 0) continue;

                if (!trackedRenderFlags.ContainsKey(handle))
                    trackedRenderFlags[handle] = (slot, (flags & RendererUnregisterBit) != 0);

                var desired = flags | RendererUnregisterBit;
                if (desired == flags) continue;
                if (!WriteUInt32(slot + 0x90, desired)) continue;
                var verify = ReadUInt32(slot + 0x90);
                if (verify is uint verified && (verified & RendererUnregisterBit) != 0)
                {
                    totalRendererWrites++;
                    writes++;
                }
            }
            return writes;
        }

        void RestoreBestEffort()
        {
            var currentEntities = CollectCurrent();
            var animatedRestored = 0;
            var animatedExpired = 0;
            foreach (var pair in trackedAnimated)
            {
                var snapshot = pair.Value;
                if (!currentEntities.Contains(snapshot.Entity) ||
                    !TryResolveExplosion(snapshot.Entity, out var liveAo, out var liveRender, out _) ||
                    liveAo != snapshot.Ao || liveRender != pair.Key)
                {
                    animatedExpired++;
                    continue;
                }

                var address = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, address);
                if (current is null) { animatedExpired++; continue; }
                var desired = snapshot.OriginalBit ? (byte)(current.Value | DisableEffectsBit) : (byte)(current.Value & 0x7F);
                if (desired == current.Value || (WriteByte(h, address, desired) && ReadByte(h, address) == desired))
                    animatedRestored++;
            }

            var rendererRestored = 0;
            var rendererExpired = 0;
            foreach (var pair in trackedRenderFlags)
            {
                if (!TryResolveRendererSlot(pair.Key, out var slot, out var flags) || slot != pair.Value.Slot)
                {
                    rendererExpired++;
                    continue;
                }
                var desired = pair.Value.OriginalUnregisterBit ? flags | RendererUnregisterBit : flags & ~RendererUnregisterBit;
                if (desired == flags || (WriteUInt32(slot + 0x90, desired) && ReadUInt32(slot + 0x90) == desired))
                    rendererRestored++;
            }

            Console.WriteLine($"EXPLOSION_PARTICLE_PULSE=BASELINE animatedRestored={animatedRestored} animatedExpired={animatedExpired} animatedTracked={trackedAnimated.Count} rendererRestored={rendererRestored} rendererExpired={rendererExpired} rendererTracked={trackedRenderFlags.Count}");
            Console.Beep(850, 100);
        }

        try
        {
            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var current = CollectCurrent();
                var writesNow = 0;
                foreach (var entity in current)
                {
                    if (entity == validationEntity) continue;
                    if (TryResolveExplosion(entity, out _, out _, out _))
                    {
                        seenPulseEntities.Add(entity);
                        writesNow += ApplyToExplosion(entity);
                    }
                }

                if (DateTime.UtcNow >= nextStatus)
                {
                    Console.WriteLine($"EXPLOSION_PARTICLE_PULSE_STATUS explosionEntities={seenPulseEntities.Count - 1} writesNow={writesNow} animatedWrites={totalAnimatedWrites} rendererWrites={totalRendererWrites} rendererTracked={trackedRenderFlags.Count}");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(2);
            }
        }
        finally
        {
            RestoreBestEffort();
            Console.WriteLine($"EXPLOSION_PARTICLE_PULSE complete explosionEntities={seenPulseEntities.Count - 1} animatedWrites={totalAnimatedWrites} rendererWrites={totalRendererWrites}.");
        }
    }

    private static void RunLocalMuzzlePulse(IntPtr h, long localPlayer)
    {
        const string TargetMetadata = "Metadata/Characters/Dex/DexFour.ao";
        const int DisableEffectsFlagOffset = 0x384;
        const byte DisableEffectsBit = 0x80;
        var pulseDuration = TimeSpan.FromSeconds(10);

        List<EffectTarget> ResolveTargets() => CollectLocalEffectTargets(h, localPlayer)
            .Where(t => t.Metadata.Equals(TargetMetadata, StringComparison.Ordinal) && PlausiblePointer(t.AnimatedRender))
            .ToList();

        var initial = ResolveTargets();
        if (initial.Count == 0)
        {
            Console.WriteLine("LOCAL_MUZZLE_PULSE FAIL reason=DexFour.ao AnimatedRender target not found; no write performed.");
            return;
        }

        var tracked = new Dictionary<long, bool>();
        var totalChanged = 0;

        int ApplyDisableEffects()
        {
            var changed = 0;
            foreach (var target in ResolveTargets())
            {
                var field = target.AnimatedRender + DisableEffectsFlagOffset;
                var current = ReadByte(h, field);
                if (current is null) continue;
                if (!tracked.ContainsKey(target.AnimatedRender))
                    tracked[target.AnimatedRender] = (current.Value & DisableEffectsBit) != 0;

                var desired = (byte)(current.Value | DisableEffectsBit);
                if (desired == current.Value) continue;
                if (!WriteByte(h, field, desired)) continue;
                var verify = ReadByte(h, field);
                if (verify is byte v && (v & DisableEffectsBit) != 0)
                {
                    changed++;
                    totalChanged++;
                }
            }
            return changed;
        }

        void Restore()
        {
            var live = ResolveTargets().ToDictionary(t => t.AnimatedRender);
            var restored = 0;
            var alreadyBaseline = 0;
            var expired = 0;
            foreach (var pair in tracked)
            {
                if (!live.ContainsKey(pair.Key))
                {
                    expired++;
                    continue;
                }

                var field = pair.Key + DisableEffectsFlagOffset;
                var current = ReadByte(h, field);
                if (current is null)
                {
                    expired++;
                    continue;
                }

                var desired = pair.Value
                    ? (byte)(current.Value | DisableEffectsBit)
                    : (byte)(current.Value & 0x7F);
                if (desired == current.Value)
                {
                    alreadyBaseline++;
                    continue;
                }
                if (WriteByte(h, field, desired) && ReadByte(h, field) == desired)
                    restored++;
            }
            Console.WriteLine($"LOCAL_MUZZLE_PULSE=BASELINE restored={restored} alreadyBaseline={alreadyBaseline} expired={expired} tracked={tracked.Count}");
            Console.Beep(850, 100);
        }

        Console.WriteLine($"LOCAL_MUZZLE_PULSE ready targets={initial.Count} metadata={TargetMetadata} duration={pulseDuration.TotalSeconds:0}s.");
        Console.WriteLine("The probe will apply GEAL DisableEffects only to DexFour.ao. Fire the SAME skill during the active window and compare the muzzle flash.");
        Console.Beep(750, 100);

        try
        {
            var firstChanged = ApplyDisableEffects();
            var firstTargets = ResolveTargets();
            var firstBitCount = firstTargets.Count(t => (ReadByte(h, t.AnimatedRender + DisableEffectsFlagOffset) ?? 0) is byte v && (v & DisableEffectsBit) != 0);
            Console.WriteLine($"LOCAL_MUZZLE_PULSE=OFF changed={firstChanged} live={firstTargets.Count} bit80={firstBitCount} totalChanged={totalChanged}");
            if (firstTargets.Count == 0 || firstBitCount != firstTargets.Count)
            {
                Console.WriteLine("LOCAL_MUZZLE_PULSE FAIL reason=DisableEffects bit not verified on all live targets; restoring.");
                return;
            }

            Console.Beep(1150, 140);
            Console.WriteLine("LOCAL_MUZZLE_PULSE ACTIVE=10s. Fire repeatedly now and watch only the muzzle flash; projectile body is not targeted.");
            var end = DateTime.UtcNow + pulseDuration;
            var nextStatus = DateTime.MinValue;
            while (DateTime.UtcNow < end)
            {
                var newlyChanged = ApplyDisableEffects();
                if (DateTime.UtcNow >= nextStatus)
                {
                    var live = ResolveTargets();
                    var bitCount = live.Count(t => (ReadByte(h, t.AnimatedRender + DisableEffectsFlagOffset) ?? 0) is byte v && (v & DisableEffectsBit) != 0);
                    Console.WriteLine($"LOCAL_MUZZLE_PULSE_STATUS live={live.Count} bit80={bitCount} newlyChanged={newlyChanged} totalChanged={totalChanged}");
                    nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                }
                Thread.Sleep(25);
            }
        }
        finally
        {
            Restore();
            Console.WriteLine("LOCAL_MUZZLE_PULSE complete.");
        }
    }

    private static void RunEffectPackDisableGateToggleProbe(IntPtr h, long localPlayer)
    {
        const int VkF9 = 0x78;
        const int VkEscape = 0x1B;
        const int AnimatedAoOffset = 0x350;
        const int EffectPackStateOffset = 0x50;
        const int DisableEffectPacksOffset = 0x2C;
        var maxOffDuration = TimeSpan.FromSeconds(15);
        var maxSessionDuration = TimeSpan.FromMinutes(2);

        (long Ao, string Metadata, long EffectPack, long State, long Field)? ResolveTarget()
        {
            var animated = EnumerateComponents(h, localPlayer)
                .FirstOrDefault(c => c.Name.Equals("Animated", StringComparison.Ordinal));
            if (animated is null) return null;

            var ao = Ptr(h, animated.Address + AnimatedAoOffset);
            if (!PlausiblePointer(ao)) return null;
            var metadata = ReadEntityMetadata(h, ao);
            if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) return null;

            var effectPack = EnumerateComponents(h, ao)
                .FirstOrDefault(c => c.Name.Equals("EffectPack", StringComparison.Ordinal));
            if (effectPack is null) return null;

            var state = Ptr(h, effectPack.Address + EffectPackStateOffset);
            if (!PlausiblePointer(state)) return null;
            return (ao, metadata, effectPack.Address, state, state + DisableEffectPacksOffset);
        }

        var resolved = ResolveTarget();
        if (resolved is null)
        {
            Console.WriteLine("EPK_GATE no AO/EffectPack/state target found; no write performed.");
            return;
        }

        var target = resolved.Value;
        var original = ReadByte(h, target.Field);
        if (original is null)
        {
            Console.WriteLine("EPK_GATE disable_effect_packs field unreadable; no write performed.");
            return;
        }

        var gateOff = false;
        var f9WasDown = false;
        var escapeWasDown = false;
        var exitRequested = false;
        var offSince = DateTime.MinValue;
        var sessionEnd = DateTime.UtcNow + maxSessionDuration;

        bool IdentityStillMatches()
        {
            var now = ResolveTarget();
            return now is not null &&
                   now.Value.Ao == target.Ao &&
                   now.Value.EffectPack == target.EffectPack &&
                   now.Value.State == target.State &&
                   now.Value.Field == target.Field &&
                   string.Equals(now.Value.Metadata, target.Metadata, StringComparison.Ordinal);
        }

        bool WriteExact(byte value)
        {
            if (!WriteByte(h, target.Field, value)) return false;
            var verify = ReadByte(h, target.Field);
            return verify == value;
        }

        bool Restore()
        {
            if (!gateOff) return true;
            if (!IdentityStillMatches())
            {
                Console.WriteLine("EPK_GATE restore skipped: target identity changed; stopping without further writes.");
                gateOff = false;
                return false;
            }

            var restored = WriteExact(original.Value);
            var verify = ReadByte(h, target.Field);
            Console.WriteLine($"EPK_GATE_EFFECTS=ON restored={restored} value={(verify is null ? "unreadable" : $"0x{verify.Value:X2}")}");
            gateOff = false;
            if (restored) Console.Beep(850, 100);
            return restored;
        }

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exitRequested = true;
        };

        Console.WriteLine($"EPK_GATE ready ao=0x{target.Ao:X} metadata={target.Metadata} EffectPack=0x{target.EffectPack:X} state=0x{target.State:X} field=state+0x{DisableEffectPacksOffset:X} baseline=0x{original.Value:X2}");
        Console.WriteLine("F9 = set disable_effect_packs=1 for max 15s; cast the test skill while OFF; F9 again = restore. ESC/Ctrl+C = restore and exit.");
        Console.WriteLine("This tests the engine's EffectPack creation gate; it does not claim to remove effects already spawned before F9.");

        try
        {
            while (!exitRequested && DateTime.UtcNow < sessionEnd)
            {
                var f9Down = (GetAsyncKeyState(VkF9) & 0x8000) != 0;
                if (f9Down && !f9WasDown)
                {
                    if (!gateOff)
                    {
                        var current = ResolveTarget();
                        if (current is null ||
                            current.Value.Ao != target.Ao ||
                            current.Value.EffectPack != target.EffectPack ||
                            current.Value.State != target.State)
                        {
                            Console.WriteLine("EPK_GATE target identity changed before write; aborting.");
                            break;
                        }

                        var baselineNow = ReadByte(h, target.Field);
                        if (baselineNow is null)
                        {
                            Console.WriteLine("EPK_GATE field unreadable before write; aborting.");
                            break;
                        }
                        original = baselineNow;

                        var wrote = WriteExact(1);
                        gateOff = wrote;
                        offSince = DateTime.UtcNow;
                        Console.WriteLine($"EPK_GATE_EFFECTS=OFF wrote={wrote} saved=0x{original.Value:X2} verified={(ReadByte(h, target.Field) == 1)}");
                        if (wrote) Console.Beep(1150, 140);
                    }
                    else
                    {
                        Restore();
                    }
                }
                f9WasDown = f9Down;

                var escapeDown = (GetAsyncKeyState(VkEscape) & 0x8000) != 0;
                if (escapeDown && !escapeWasDown) exitRequested = true;
                escapeWasDown = escapeDown;

                if (gateOff)
                {
                    if (!IdentityStillMatches())
                    {
                        Console.WriteLine("EPK_GATE target identity changed while OFF; stopping writes.");
                        gateOff = false;
                        break;
                    }

                    // Keep the gate asserted during this short test window in case the engine refreshes the config byte.
                    WriteExact(1);
                    if (DateTime.UtcNow - offSince >= maxOffDuration)
                    {
                        Console.WriteLine("EPK_GATE auto-restore after 15s safety window.");
                        Restore();
                    }
                }

                Thread.Sleep(50);
            }
        }
        finally
        {
            if (gateOff) Restore();
            Console.WriteLine("EPK_GATE complete.");
        }
    }

    private static void RunParticleF0ToggleProbe(IntPtr h, long localPlayer)
    {
        const string targetMetadata = "Metadata/Characters/Dex/DexFour.ao";
        const int fieldOffset = 0xF0;
        const int VkF9 = 0x78;
        const int VkEscape = 0x1B;
        var maxOffDuration = TimeSpan.FromSeconds(15);
        var maxSessionDuration = TimeSpan.FromMinutes(2);

        (long Entity, long Component)? ResolveTarget()
        {
            foreach (var target in CollectLocalEffectTargets(h, localPlayer))
            {
                if (!string.Equals(target.Metadata, targetMetadata, StringComparison.Ordinal)) continue;
                var particle = EnumerateComponents(h, target.Entity)
                    .FirstOrDefault(c => c.Name.Equals("ParticleEffects", StringComparison.Ordinal));
                if (particle is not null) return (target.Entity, particle.Address);
            }
            return null;
        }

        var resolved = ResolveTarget();
        if (resolved is null)
        {
            Console.WriteLine("F0_PROBE no ParticleEffects target found; no write performed.");
            return;
        }

        var entity = resolved.Value.Entity;
        var component = resolved.Value.Component;
        var fieldAddress = component + fieldOffset;
        var original = ReadBytes(h, fieldAddress, 4);
        if (original is null)
        {
            Console.WriteLine("F0_PROBE target field unreadable; no write performed.");
            return;
        }

        var originalFloat = BitConverter.ToSingle(original, 0);
        if (!float.IsFinite(originalFloat))
        {
            Console.WriteLine($"F0_PROBE unsafe non-finite baseline={originalFloat}; no write performed.");
            return;
        }

        var zero = BitConverter.GetBytes(0.0f);
        var effectsOff = false;
        var f9WasDown = false;
        var escapeWasDown = false;
        var exitRequested = false;
        var offSince = DateTime.MinValue;
        var sessionEnd = DateTime.UtcNow + maxSessionDuration;
        var lastAppliedLog = DateTime.MinValue;

        bool IdentityStillMatches()
        {
            if (!string.Equals(ReadEntityMetadata(h, entity), targetMetadata, StringComparison.Ordinal)) return false;
            return EnumerateComponents(h, entity).Any(c =>
                c.Name.Equals("ParticleEffects", StringComparison.Ordinal) && c.Address == component);
        }

        bool WriteExact(byte[] bytes)
        {
            return WriteProcessMemory(h, new IntPtr(fieldAddress), bytes, (UIntPtr)bytes.Length, out var written) &&
                   written.ToUInt64() == (ulong)bytes.Length;
        }

        bool Restore()
        {
            if (!effectsOff) return true;
            if (!IdentityStillMatches())
            {
                Console.WriteLine("F0_PROBE restore skipped: target identity changed; stopping without further writes.");
                effectsOff = false;
                return false;
            }
            var ok = WriteExact(original);
            var verify = ReadBytes(h, fieldAddress, 4);
            var restored = ok && verify is not null && verify.SequenceEqual(original);
            Console.WriteLine($"F0_PROBE_EFFECTS=ON restored={restored} value={(verify is null ? "unreadable" : BitConverter.ToSingle(verify, 0).ToString("R"))}");
            effectsOff = false;
            if (restored) Console.Beep(850, 100);
            return restored;
        }

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exitRequested = true;
        };

        Console.WriteLine($"F0_PROBE ready entity=0x{entity:X} ParticleEffects=0x{component:X} field=+0x{fieldOffset:X} baselineFloat={originalFloat:R} baselineBytes={BitConverter.ToString(original)}");
        Console.WriteLine("F9 = set ParticleEffects+0xF0 float to 0.0 for max 15s; F9 again = restore; ESC/Ctrl+C = restore and exit. This is a bounded candidate test, not a final effect filter.");

        try
        {
            while (!exitRequested && DateTime.UtcNow < sessionEnd)
            {
                var f9Down = (GetAsyncKeyState(VkF9) & 0x8000) != 0;
                if (f9Down && !f9WasDown)
                {
                    if (!effectsOff)
                    {
                        if (!IdentityStillMatches())
                        {
                            Console.WriteLine("F0_PROBE target identity changed before write; aborting.");
                            break;
                        }
                        original = ReadBytes(h, fieldAddress, 4) ?? original;
                        originalFloat = BitConverter.ToSingle(original, 0);
                        if (!float.IsFinite(originalFloat))
                        {
                            Console.WriteLine("F0_PROBE non-finite value at toggle time; aborting without write.");
                            break;
                        }
                        var wrote = WriteExact(zero);
                        var verify = ReadBytes(h, fieldAddress, 4);
                        var zeroVerified = wrote && verify is not null && verify.SequenceEqual(zero);
                        effectsOff = zeroVerified;
                        offSince = DateTime.UtcNow;
                        Console.WriteLine($"F0_PROBE_EFFECTS=OFF wrote={wrote} verified={zeroVerified} savedFloat={originalFloat:R}");
                        if (zeroVerified) Console.Beep(1150, 140);
                    }
                    else
                    {
                        Restore();
                    }
                }
                f9WasDown = f9Down;

                var escapeDown = (GetAsyncKeyState(VkEscape) & 0x8000) != 0;
                if (escapeDown && !escapeWasDown) exitRequested = true;
                escapeWasDown = escapeDown;

                if (effectsOff)
                {
                    if (!IdentityStillMatches())
                    {
                        Console.WriteLine("F0_PROBE target identity changed while OFF; stopping writes.");
                        effectsOff = false;
                        break;
                    }

                    // The game updates this field during casts, so keep the candidate value enforced only
                    // inside this short bounded probe window.
                    WriteExact(zero);
                    if (DateTime.UtcNow - lastAppliedLog >= TimeSpan.FromSeconds(2))
                    {
                        var verify = ReadBytes(h, fieldAddress, 4);
                        Console.WriteLine($"F0_PROBE holdZero={(verify is not null && verify.SequenceEqual(zero))}");
                        lastAppliedLog = DateTime.UtcNow;
                    }

                    if (DateTime.UtcNow - offSince >= maxOffDuration)
                    {
                        Console.WriteLine("F0_PROBE auto-restore after 15s safety window.");
                        Restore();
                    }
                }

                Thread.Sleep(50);
            }
        }
        finally
        {
            if (effectsOff) Restore();
            Console.WriteLine("F0_PROBE complete.");
        }
    }

    private static void RunF9Toggle(IntPtr h, long localPlayer)
    {
        const int VkF9 = 0x78;
        const int VkEscape = 0x1B;

        var tracked = new Dictionary<long, EffectBitSnapshot>();
        var effectsOff = false;
        var f9WasDown = false;
        var escapeWasDown = false;
        var exitRequested = false;

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exitRequested = true;
        };

        Console.WriteLine("F9_TOGGLE ready. Initial state=ON");
        Console.WriteLine("F9 = toggle local skill/attachment visual effects; ESC/Ctrl+C = restore and exit");
        PrintCurrentTargets(h, localPlayer);

        try
        {
            while (!exitRequested)
            {
                var f9Down = (GetAsyncKeyState(VkF9) & 0x8000) != 0;
                if (f9Down && !f9WasDown)
                {
                    effectsOff = !effectsOff;
                    if (effectsOff)
                    {
                        var changed = ApplyLocalEffectOff(h, localPlayer, tracked);
                        Console.WriteLine($"F9_EFFECTS=OFF changed={changed} tracked={tracked.Count}");
                    }
                    else
                    {
                        var restored = RestoreLocalEffects(h, localPlayer, tracked);
                        Console.WriteLine($"F9_EFFECTS=ON restored={restored}");
                    }
                }
                f9WasDown = f9Down;

                var escapeDown = (GetAsyncKeyState(VkEscape) & 0x8000) != 0;
                if (escapeDown && !escapeWasDown) exitRequested = true;
                escapeWasDown = escapeDown;

                if (effectsOff)
                    ApplyLocalEffectOff(h, localPlayer, tracked);

                Thread.Sleep(100);
            }
        }
        finally
        {
            var restored = RestoreLocalEffects(h, localPlayer, tracked);
            Console.WriteLine($"F9_TOGGLE exit restore={restored}");
        }
    }

    private static int ApplyLocalEffectOff(IntPtr h, long localPlayer, Dictionary<long, EffectBitSnapshot> tracked)
    {
        var changed = 0;
        foreach (var target in CollectLocalEffectTargets(h, localPlayer))
        {
            var address = target.AnimatedRender + 0x384;
            var current = ReadByte(h, address);
            if (current is null) continue;

            if (!tracked.TryGetValue(target.AnimatedRender, out var snapshot) ||
                snapshot.Entity != target.Entity ||
                !string.Equals(snapshot.Metadata, target.Metadata, StringComparison.Ordinal))
            {
                snapshot = new EffectBitSnapshot(target.Entity, target.Metadata, (current.Value & 0x80) != 0);
                tracked[target.AnimatedRender] = snapshot;
            }

            if ((current.Value & 0x80) != 0) continue;
            if (WriteByte(h, address, (byte)(current.Value | 0x80))) changed++;
        }
        return changed;
    }

    private static int RestoreLocalEffects(IntPtr h, long localPlayer, Dictionary<long, EffectBitSnapshot> tracked)
    {
        var currentTargets = CollectLocalEffectTargets(h, localPlayer).ToDictionary(t => t.AnimatedRender);
        var restored = 0;

        foreach (var pair in tracked.ToArray())
        {
            if (!currentTargets.TryGetValue(pair.Key, out var target)) continue;
            var snapshot = pair.Value;
            if (snapshot.Entity != target.Entity ||
                !string.Equals(snapshot.Metadata, target.Metadata, StringComparison.Ordinal)) continue;

            var address = pair.Key + 0x384;
            var current = ReadByte(h, address);
            if (current is null) continue;
            var desired = snapshot.OriginalBit
                ? (byte)(current.Value | 0x80)
                : (byte)(current.Value & 0x7F);
            if (desired != current.Value && WriteByte(h, address, desired)) restored++;
        }

        tracked.Clear();
        return restored;
    }

    private static List<EffectTarget> CollectLocalEffectTargets(IntPtr h, long localPlayer)
    {
        const int scanBytes = 0x300;
        const int maxVectorEntries = 512;
        var ownerBytes = ReadBytes(h, localPlayer, scanBytes);
        var result = new Dictionary<long, EffectTarget>();
        if (ownerBytes is null) return result.Values.ToList();

        var seenVectors = new HashSet<string>(StringComparer.Ordinal);
        for (var off = 0; off + 24 <= ownerBytes.Length; off += 8)
        {
            var header = localPlayer + off;
            if (!TryGetVectorShape(h, header, out var first, out var count, out var capacity)) continue;
            if (count > maxVectorEntries) continue;
            var vectorKey = $"{first:X}:{count}:{capacity}";
            if (!seenVectors.Add(vectorKey)) continue;

            for (var i = 0; i < (int)count; i++)
            {
                var entity = Ptr(h, first + i * 8L);
                if (entity == 0 || entity == localPlayer) continue;
                var metadata = ReadEntityMetadata(h, entity);
                if (!IsLocalVisualEffectMetadata(metadata)) continue;

                var components = EnumerateComponents(h, entity);
                var animated = components.FirstOrDefault(c => c.Name.Equals("AnimatedRender", StringComparison.Ordinal));
                if (animated is null) continue;
                var hasEffectPayload = components.Any(c =>
                    c.Name.Equals("ParticleEffects", StringComparison.Ordinal) ||
                    c.Name.Equals("EffectPack", StringComparison.Ordinal));
                if (!hasEffectPayload) continue;

                result[animated.Address] = new EffectTarget(entity, metadata, animated.Address);
            }
        }

        return result.Values.OrderBy(t => t.Metadata, StringComparer.Ordinal).ToList();
    }

    private static bool IsLocalVisualEffectMetadata(string metadata)
    {
        if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) return false;
        if (metadata.Contains("/Terrain/", StringComparison.OrdinalIgnoreCase)) return false;
        if (metadata.Contains("weather_attachments", StringComparison.OrdinalIgnoreCase)) return false;
        if (metadata.Contains("/Environment", StringComparison.OrdinalIgnoreCase)) return false;
        if (metadata.Contains("Hideout", StringComparison.OrdinalIgnoreCase)) return false;
        return metadata.StartsWith("Metadata/Characters/", StringComparison.OrdinalIgnoreCase) ||
               metadata.StartsWith("Metadata/Effects/", StringComparison.OrdinalIgnoreCase) ||
               metadata.StartsWith("Metadata/Monsters/", StringComparison.OrdinalIgnoreCase);
    }

    private static void PrintCurrentTargets(IntPtr h, long localPlayer)
    {
        var targets = CollectLocalEffectTargets(h, localPlayer);
        Console.WriteLine($"F9_TARGETS count={targets.Count}");
        foreach (var target in targets.Take(20))
        {
            var flag = ReadByte(h, target.AnimatedRender + 0x384);
            var text = flag is null ? "unreadable" : $"0x{flag.Value:X2} bit80={((flag.Value & 0x80) != 0)}";
            Console.WriteLine($"  target entity=0x{target.Entity:X} animated=0x{target.AnimatedRender:X} flag={text} metadata={target.Metadata}");
        }
    }

    private static bool WriteByte(IntPtr h, long address, byte value)
    {
        var buffer = new[] { value };
        return WriteProcessMemory(h, new IntPtr(address), buffer, (UIntPtr)1, out var written) && written.ToUInt64() == 1;
    }

    private static void ScanPointerFields(IntPtr h, long owner, int size)
    {
        var bytes = ReadBytes(h, owner, size);
        if (bytes is null) return;

        var seen = new HashSet<long>();
        for (var off = 0; off + 8 <= bytes.Length; off += 8)
        {
            var ptr = BitConverter.ToInt64(bytes, off);
            if (!PlausiblePointer(ptr) || !seen.Add(ptr)) continue;
            var flag = ReadByte(h, ptr + 0x384);
            if (flag is null) continue;

            // +0x384 is the byte touched by PoE2's own GEAL DisableEffects/EnableEffects pair.
            Console.WriteLine($"  field+0x{off:X3} -> 0x{ptr:X}; byte[+0x384]=0x{flag.Value:X2}; effectBit={(flag.Value & 0x80) != 0}");
        }
    }

    private static List<ComponentInfo> EnumerateComponents(IntPtr h, long entity)
    {
        var result = new List<ComponentInfo>();
        var details = Ptr(h, entity + EntityEntityDetailsPtr);
        if (details == 0) return result;
        var lookup = Ptr(h, details + EntityDetailsComponentLookUpPtr);
        if (lookup == 0) return result;

        if (!TryReadLong(h, entity + EntityComponentList, out var compFirst)) return result;
        if (!TryReadLong(h, entity + EntityComponentList + 8, out var compLast)) return result;
        var compCount = (compLast - compFirst) / 8;
        if (!PlausiblePointer(compFirst) || compCount is <= 0 or > 512) return result;

        var bucketFirst = Ptr(h, lookup + ComponentLookUpNameAndIndexBucket);
        var bucketLast = Ptr(h, lookup + ComponentLookUpNameAndIndexBucket + 8);
        var entries = (bucketLast - bucketFirst) / ComponentLookUpEntryStride;
        if (!PlausiblePointer(bucketFirst) || entries is <= 0 or > 512) return result;

        var byIndex = new Dictionary<int, string>();
        for (long i = 0; i < entries; i++)
        {
            var entry = bucketFirst + i * ComponentLookUpEntryStride;
            var namePtr = Ptr(h, entry);
            if (namePtr == 0 || !TryReadInt(h, entry + 8, out var index)) continue;
            if (index < 0 || index >= compCount) continue;
            var name = ReadUtf8(h, namePtr, 64);
            if (string.IsNullOrWhiteSpace(name)) continue;
            byIndex[index] = name;
        }

        foreach (var kv in byIndex.OrderBy(k => k.Key))
        {
            var address = Ptr(h, compFirst + kv.Key * 8);
            if (address != 0) result.Add(new ComponentInfo(kv.Value, kv.Key, address));
        }
        return result;
    }

    private static void WatchPotentialEffectEntities(IntPtr h, long areaInstance, long localPlayer, int seconds)
    {
        var headers = DiscoverEntityVectorHeaders(h, areaInstance, localPlayer);
        Console.WriteLine($"WATCH headers={headers.Count} duration={seconds}s interval=100ms (READ-ONLY)");
        if (headers.Count == 0)
        {
            Console.WriteLine("WATCH no entity-vector candidates discovered.");
            return;
        }

        var previous = CollectEntitiesFromHeaders(h, headers);
        var interestingKnown = new HashSet<long>();
        Console.WriteLine($"WATCH baselineEntities={previous.Count}");
        foreach (var entity in previous.OrderBy(v => v))
            ReportInterestingEntity(h, entity, "BASE", interestingKnown, includeNonInteresting: false);

        var endAt = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < endAt)
        {
            Thread.Sleep(100);
            var current = CollectEntitiesFromHeaders(h, headers);

            foreach (var entity in current.Except(previous))
                ReportInterestingEntity(h, entity, "NEW", interestingKnown, includeNonInteresting: true);

            foreach (var entity in previous.Except(current))
            {
                if (interestingKnown.Remove(entity))
                    Console.WriteLine($"GONE_EFFECT entity=0x{entity:X}");
            }

            previous = current;
        }

        Console.WriteLine("WATCH complete.");
    }

    private static List<long> DiscoverEntityVectorHeaders(IntPtr h, long areaInstance, long localPlayer)
    {
        const int areaScanSize = 0x1800;
        var result = new List<long>();
        var areaBytes = ReadBytes(h, areaInstance, areaScanSize);
        if (areaBytes is null) return result;

        var seenTriples = new HashSet<string>(StringComparer.Ordinal);
        var seenOwners = new HashSet<long>();

        void Consider(long header)
        {
            if (!TryGetVectorShape(h, header, out var first, out var count, out var capacity)) return;
            var key = $"{first:X}:{count}:{capacity}";
            if (!seenTriples.Add(key)) return;

            var sampleCount = (int)Math.Min(count, 128);
            var validMetadata = 0;
            var containsLocal = false;
            for (var i = 0; i < sampleCount; i++)
            {
                var entity = Ptr(h, first + i * 8L);
                if (entity == 0) continue;
                if (entity == localPlayer) containsLocal = true;
                if (ReadEntityMetadata(h, entity).StartsWith("Metadata/", StringComparison.Ordinal)) validMetadata++;
            }

            if (validMetadata >= 1 || containsLocal) result.Add(header);
        }

        for (var off = 0; off + 24 <= areaBytes.Length; off += 8)
            Consider(areaInstance + off);

        for (var off = 0; off + 8 <= areaBytes.Length; off += 8)
        {
            var owner = BitConverter.ToInt64(areaBytes, off);
            if (!PlausiblePointer(owner) || !seenOwners.Add(owner)) continue;
            for (var inner = 0; inner <= 0x100; inner += 8)
                Consider(owner + inner);
        }

        return result;
    }

    private static HashSet<long> CollectEntitiesFromHeaders(IntPtr h, List<long> headers)
    {
        var result = new HashSet<long>();
        foreach (var header in headers)
        {
            if (!TryGetVectorShape(h, header, out var first, out var count, out _)) continue;
            var limit = (int)Math.Min(count, 5000);
            for (var i = 0; i < limit; i++)
            {
                var entity = Ptr(h, first + i * 8L);
                if (entity == 0) continue;
                if (ReadEntityMetadata(h, entity).StartsWith("Metadata/", StringComparison.Ordinal))
                    result.Add(entity);
            }
        }
        return result;
    }

    private static bool TryGetVectorShape(IntPtr h, long header, out long first, out long count, out long capacity)
    {
        first = 0;
        count = 0;
        capacity = 0;
        var triple = ReadBytes(h, header, 24);
        if (triple is null) return false;

        first = BitConverter.ToInt64(triple, 0);
        var last = BitConverter.ToInt64(triple, 8);
        var end = BitConverter.ToInt64(triple, 16);
        if (!PlausiblePointer(first) || !PlausiblePointer(last) || !PlausiblePointer(end)) return false;
        if (last < first || end < last) return false;
        var usedBytes = last - first;
        var capacityBytes = end - first;
        if ((usedBytes & 7) != 0 || (capacityBytes & 7) != 0) return false;

        count = usedBytes / 8;
        capacity = capacityBytes / 8;
        return count is >= 1 and <= 50000 && capacity >= count && capacity <= 100000;
    }

    private static void ReportInterestingEntity(
        IntPtr h,
        long entity,
        string prefix,
        HashSet<long> interestingKnown,
        bool includeNonInteresting)
    {
        var metadata = ReadEntityMetadata(h, entity);
        if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) return;

        var components = EnumerateComponents(h, entity);
        var interesting = components.Where(c =>
            c.Name.Equals("AnimatedRender", StringComparison.Ordinal) ||
            c.Name.Equals("ParticleEffects", StringComparison.Ordinal) ||
            c.Name.Equals("EffectPack", StringComparison.Ordinal)).ToList();

        if (interesting.Count == 0)
        {
            if (includeNonInteresting)
                Console.WriteLine($"{prefix}_ENTITY entity=0x{entity:X} metadata={metadata} components={components.Count}");
            return;
        }

        interestingKnown.Add(entity);
        Console.WriteLine($"{prefix}_EFFECT entity=0x{entity:X} metadata={metadata}");
        foreach (var c in interesting)
        {
            var flag = ReadByte(h, c.Address + 0x384);
            var flagText = flag is null ? "unreadable" : $"0x{flag.Value:X2} bit80={((flag.Value & 0x80) != 0)}";
            Console.WriteLine($"  component={c.Name} addr=0x{c.Address:X} byte+0x384={flagText}");
        }
    }

    private static void ScanAreaForEntityVectors(IntPtr h, long areaInstance, long localPlayer)
    {
        const int areaScanSize = 0x1800;
        var areaBytes = ReadBytes(h, areaInstance, areaScanSize);
        if (areaBytes is null)
        {
            Console.WriteLine("  AreaInstance unreadable.");
            return;
        }

        var seenHeaders = new HashSet<string>(StringComparer.Ordinal);
        var seenOwners = new HashSet<long>();

        // First inspect vector-shaped triples embedded directly in AreaInstance.
        for (var off = 0; off + 24 <= areaBytes.Length; off += 8)
        {
            var header = areaInstance + off;
            TryReportEntityVector(h, header, $"AreaInstance+0x{off:X}", localPlayer, seenHeaders);
        }

        // Then inspect vector-shaped triples inside objects pointed to by AreaInstance fields.
        // This remains bounded/read-only and catches common AreaInstance -> collection-owner -> vector layouts.
        for (var off = 0; off + 8 <= areaBytes.Length; off += 8)
        {
            var owner = BitConverter.ToInt64(areaBytes, off);
            if (!PlausiblePointer(owner) || !seenOwners.Add(owner)) continue;
            for (var inner = 0; inner <= 0x100; inner += 8)
                TryReportEntityVector(h, owner + inner, $"AreaInstance+0x{off:X}->0x{owner:X}+0x{inner:X}", localPlayer, seenHeaders);
        }
    }

    private static void TryReportEntityVector(
        IntPtr h,
        long header,
        string label,
        long localPlayer,
        HashSet<string> seenHeaders)
    {
        var triple = ReadBytes(h, header, 24);
        if (triple is null) return;

        var first = BitConverter.ToInt64(triple, 0);
        var last = BitConverter.ToInt64(triple, 8);
        var end = BitConverter.ToInt64(triple, 16);
        if (!PlausiblePointer(first) || !PlausiblePointer(last) || !PlausiblePointer(end)) return;
        if (last < first || end < last) return;
        var usedBytes = last - first;
        var capacityBytes = end - first;
        if ((usedBytes & 7) != 0 || (capacityBytes & 7) != 0) return;

        var count = usedBytes / 8;
        var capacity = capacityBytes / 8;
        if (count is < 2 or > 50000 || capacity < count || capacity > 100000) return;
        var key = $"{first:X}:{last:X}:{end:X}";
        if (!seenHeaders.Add(key)) return;

        var sampleCount = (int)Math.Min(count, 128);
        var validMetadata = 0;
        var containsLocalPlayer = false;
        for (var i = 0; i < sampleCount; i++)
        {
            var entity = Ptr(h, first + i * 8L);
            if (entity == 0) continue;
            if (entity == localPlayer) containsLocalPlayer = true;
            var metadata = ReadEntityMetadata(h, entity);
            if (metadata.StartsWith("Metadata/", StringComparison.Ordinal)) validMetadata++;
        }

        if (validMetadata < 3 && !containsLocalPlayer) return;

        Console.WriteLine($"  VECTOR {label} first=0x{first:X} count={count} capacity={capacity} sampleMetadata={validMetadata} localPlayerInSample={containsLocalPlayer}");

        var fullCount = (int)Math.Min(count, 5000);
        var entityCount = 0;
        var interestingCount = 0;
        for (var i = 0; i < fullCount; i++)
        {
            var entity = Ptr(h, first + i * 8L);
            if (entity == 0) continue;
            var metadata = ReadEntityMetadata(h, entity);
            if (!metadata.StartsWith("Metadata/", StringComparison.Ordinal)) continue;
            entityCount++;

            var components = EnumerateComponents(h, entity);
            var interesting = components.Where(c =>
                c.Name.Equals("AnimatedRender", StringComparison.Ordinal) ||
                c.Name.Equals("ParticleEffects", StringComparison.Ordinal) ||
                c.Name.Equals("EffectPack", StringComparison.Ordinal)).ToList();
            if (interesting.Count == 0) continue;

            interestingCount++;
            Console.WriteLine($"    EFFECT_ENTITY[{i}] entity=0x{entity:X} metadata={metadata}");
            foreach (var c in interesting)
            {
                var flag = ReadByte(h, c.Address + 0x384);
                var flagText = flag is null ? "unreadable" : $"0x{flag.Value:X2} bit80={((flag.Value & 0x80) != 0)}";
                Console.WriteLine($"      component={c.Name} addr=0x{c.Address:X} byte+0x384={flagText}");
            }

            if (interestingCount >= 50)
            {
                Console.WriteLine("    ... interesting entity output capped at 50 ...");
                break;
            }
        }

        Console.WriteLine($"  VECTOR_SUMMARY inspected={fullCount} validEntities={entityCount} interestingEffects={interestingCount}");
    }

    private static void RunDynamicCullingToggleProbe(IntPtr h, long moduleBase, bool autoPulse = false)
    {
        const long RuntimeWrapperRva = 0x468C538;
        const int CullingAmountOffset = 0x108F4;
        const int CullingMasterOffset = 0x108FC;
        const int CullingSinkOffset = 0x108FD;
        const int VkF9 = 0x78;
        const int VkEscape = 0x1B;
        var maxForcedDuration = TimeSpan.FromSeconds(12);
        var maxSessionDuration = TimeSpan.FromMinutes(2);
        var wrapper = moduleBase + RuntimeWrapperRva;

        long ResolveRuntime()
        {
            var current = Ptr(h, wrapper + 0x8);
            return PlausiblePointer(current) ? current : 0;
        }

        var runtime = ResolveRuntime();
        if (runtime == 0)
        {
            Console.WriteLine("DYN_CULL_TEST runtime object unavailable; no write performed.");
            return;
        }

        var originalSinkRead = ReadByte(h, runtime + CullingSinkOffset);
        var master = ReadByte(h, runtime + CullingMasterOffset);
        var originalAmountsRead = ReadBytes(h, runtime + CullingAmountOffset, 8);
        if (originalSinkRead is null || master is null || originalAmountsRead is null)
        {
            Console.WriteLine("DYN_CULL_TEST baseline unreadable; no write performed.");
            return;
        }
        if (master.Value == 0)
        {
            Console.WriteLine("DYN_CULL_TEST master gate is 0; refusing to alter master gate. No write performed.");
            return;
        }
        var originalSink = originalSinkRead.Value;
        var originalAmounts = originalAmountsRead;

        var forcedAmounts = new byte[8];
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, forcedAmounts, 0, 4);
        Buffer.BlockCopy(BitConverter.GetBytes(1.0f), 0, forcedAmounts, 4, 4);
        var active = false;
        var exitRequested = false;
        var f9WasDown = false;
        var escapeWasDown = false;
        var forcedSince = DateTime.MinValue;
        var sessionEnd = DateTime.UtcNow + maxSessionDuration;
        var nextStatus = DateTime.MinValue;

        bool RuntimeStillMatches() => ResolveRuntime() == runtime;

        bool WriteExact(long address, byte[] bytes)
        {
            return WriteProcessMemory(h, new IntPtr(address), bytes, (UIntPtr)bytes.Length, out var written) &&
                   written.ToUInt64() == (ulong)bytes.Length;
        }

        bool ForceMaximum(bool verify)
        {
            if (!RuntimeStillMatches()) return false;
            if (!WriteByte(h, runtime + CullingSinkOffset, 1)) return false;
            if (!WriteExact(runtime + CullingAmountOffset, forcedAmounts)) return false;
            if (!verify) return true;
            var sinkNow = ReadByte(h, runtime + CullingSinkOffset);
            var amountsNow = ReadBytes(h, runtime + CullingAmountOffset, 8);
            return sinkNow == 1 && amountsNow is not null && amountsNow.SequenceEqual(forcedAmounts);
        }

        bool Restore()
        {
            if (!active) return true;
            if (!RuntimeStillMatches())
            {
                Console.WriteLine("DYN_CULL_TEST restore skipped: runtime object identity changed; stopping without further writes.");
                active = false;
                return false;
            }

            var amountRestored = WriteExact(runtime + CullingAmountOffset, originalAmounts);
            var sinkRestored = WriteByte(h, runtime + CullingSinkOffset, originalSink);
            var sinkNow = ReadByte(h, runtime + CullingSinkOffset);
            var amountNow = ReadBytes(h, runtime + CullingAmountOffset, 8);
            var exact = amountRestored && sinkRestored && sinkNow == originalSink && amountNow is not null && amountNow.SequenceEqual(originalAmounts);
            Console.WriteLine($"DYN_CULL_TEST=BASELINE restored={exact} sink={(sinkNow is byte s ? $"0x{s:X2}" : "unreadable")} amount={(amountNow is { Length: 8 } ? BitConverter.ToSingle(amountNow, 0).ToString("0.###") : "unreadable")} previous={(amountNow is { Length: 8 } ? BitConverter.ToSingle(amountNow, 4).ToString("0.###") : "unreadable")}");
            active = false;
            if (exact) Console.Beep(850, 100);
            return exact;
        }

        Console.CancelKeyPress += (_, e) =>
        {
            e.Cancel = true;
            exitRequested = true;
        };

        Console.WriteLine($"DYN_CULL_TEST ready wrapper=0x{wrapper:X} runtime=0x{runtime:X} master=0x{master.Value:X2} baselineSink=0x{originalSink:X2} baselineAmount={BitConverter.ToSingle(originalAmounts, 0):0.###} baselinePrevious={BitConverter.ToSingle(originalAmounts, 4):0.###}");
        Console.WriteLine(autoPulse
            ? "AUTO PULSE = force runtime dynamic-culling amount=1.0 for max 12s, then exact restore. Cast the SAME projectile skill repeatedly after the high beep."
            : "F9 = force runtime dynamic-culling amount=1.0 for max 12s; cast the SAME projectile skill repeatedly while forced. F9 again = exact restore. ESC/Ctrl+C = restore and exit.");
        Console.WriteLine("This probe changes only the runtime graphics culling sink/strength fields identified by the validated DisplaySettings -> graphics runtime chain.");

        if (autoPulse)
        {
            Console.WriteLine("DYN_CULL_TEST auto pulse starting in 2 seconds...");
            Console.Beep(750, 100);
            Thread.Sleep(900);
            Console.Beep(850, 100);
            Thread.Sleep(900);
            var wrote = ForceMaximum(true);
            active = wrote;
            forcedSince = DateTime.UtcNow;
            nextStatus = DateTime.UtcNow;
            Console.WriteLine($"DYN_CULL_TEST=MAX wrote={wrote} savedSink=0x{originalSink:X2} savedAmount={BitConverter.ToSingle(originalAmounts, 0):0.###} savedPrevious={BitConverter.ToSingle(originalAmounts, 4):0.###}");
            if (wrote) Console.Beep(1200, 180);
            else exitRequested = true;
        }

        try
        {
            while (!exitRequested && DateTime.UtcNow < sessionEnd)
            {
                var f9Down = (GetAsyncKeyState(VkF9) & 0x8000) != 0;
                if (f9Down && !f9WasDown)
                {
                    if (!active)
                    {
                        if (!RuntimeStillMatches())
                        {
                            Console.WriteLine("DYN_CULL_TEST runtime identity changed before write; aborting.");
                            break;
                        }

                        var refreshedSink = ReadByte(h, runtime + CullingSinkOffset);
                        var refreshedAmounts = ReadBytes(h, runtime + CullingAmountOffset, 8);
                        if (refreshedSink is null || refreshedAmounts is null)
                        {
                            Console.WriteLine("DYN_CULL_TEST baseline refresh failed; aborting.");
                            break;
                        }
                        originalSink = refreshedSink.Value;
                        originalAmounts = refreshedAmounts;

                        var wrote = ForceMaximum(true);
                        active = wrote;
                        forcedSince = DateTime.UtcNow;
                        nextStatus = DateTime.UtcNow;
                        Console.WriteLine($"DYN_CULL_TEST=MAX wrote={wrote} savedSink=0x{originalSink:X2} savedAmount={BitConverter.ToSingle(originalAmounts, 0):0.###} savedPrevious={BitConverter.ToSingle(originalAmounts, 4):0.###}");
                        if (wrote) Console.Beep(1150, 140);
                    }
                    else
                    {
                        Restore();
                    }
                }
                f9WasDown = f9Down;

                var escapeDown = (GetAsyncKeyState(VkEscape) & 0x8000) != 0;
                if (escapeDown && !escapeWasDown) exitRequested = true;
                escapeWasDown = escapeDown;

                if (active)
                {
                    if (!RuntimeStillMatches())
                    {
                        Console.WriteLine("DYN_CULL_TEST runtime identity changed while forced; stopping writes.");
                        active = false;
                        break;
                    }

                    // The engine recomputes these values every frame; reassert only during this short visual test window.
                    if (!ForceMaximum(false))
                    {
                        Console.WriteLine("DYN_CULL_TEST reassert failed; restoring and stopping.");
                        Restore();
                        break;
                    }

                    if (DateTime.UtcNow >= nextStatus)
                    {
                        var now = ReadBytes(h, runtime + CullingAmountOffset, 8);
                        var sinkNow = ReadByte(h, runtime + CullingSinkOffset);
                        Console.WriteLine($"DYN_CULL_TEST_STATUS sink={(sinkNow is byte s ? $"0x{s:X2}" : "unreadable")} amount={(now is { Length: 8 } ? BitConverter.ToSingle(now, 0).ToString("0.###") : "unreadable")} previous={(now is { Length: 8 } ? BitConverter.ToSingle(now, 4).ToString("0.###") : "unreadable")}");
                        nextStatus = DateTime.UtcNow + TimeSpan.FromSeconds(1);
                    }

                    if (DateTime.UtcNow - forcedSince >= maxForcedDuration)
                    {
                        Console.WriteLine("DYN_CULL_TEST auto-restore after 12s safety window.");
                        Restore();
                        if (autoPulse) exitRequested = true;
                    }
                }

                Thread.Sleep(active ? 2 : 25);
            }
        }
        finally
        {
            if (active) Restore();
            Console.WriteLine("DYN_CULL_TEST complete.");
        }
    }

    private static void TraceDynamicCullingRegistry(IntPtr h, long moduleBase)
    {
        const long SettingsRegistryRva = 0x4698C20;
        var registry = moduleBase + SettingsRegistryRva;
        Console.WriteLine($"DYNAMIC_CULLING_REGISTRY registry=0x{registry:X} rva=0x{SettingsRegistryRva:X} READ_ONLY");

        string ReadUtf16Z(long address, int maxChars = 96)
        {
            if (!PlausiblePointer(address)) return string.Empty;
            var bytes = ReadBytes(h, address, maxChars * 2);
            if (bytes is null) return string.Empty;
            var chars = new List<char>();
            for (var i = 0; i + 1 < bytes.Length; i += 2)
            {
                var ch = (char)BitConverter.ToUInt16(bytes, i);
                if (ch == '\0') break;
                if (char.IsControl(ch) || ch > 0x7E) return string.Empty;
                chars.Add(ch);
            }
            return chars.Count >= 3 ? new string(chars.ToArray()) : string.Empty;
        }

        void DumpPointerBlock(string label, long address, int size)
        {
            var bytes = ReadBytes(h, address, size);
            if (bytes is null)
            {
                Console.WriteLine($"{label} addr=0x{address:X} unreadable");
                return;
            }

            Console.WriteLine($"{label} addr=0x{address:X} size=0x{size:X}");
            for (var off = 0; off + 8 <= bytes.Length; off += 8)
            {
                var value = BitConverter.ToInt64(bytes, off);
                var text = PlausiblePointer(value) ? ReadUtf16Z(value) : string.Empty;
                var suffix = string.IsNullOrEmpty(text) ? string.Empty : $" utf16=\"{text}\"";
                Console.WriteLine($"  +0x{off:X3} qword=0x{unchecked((ulong)value):X16}{suffix}");
            }
        }

        DumpPointerBlock("REGISTRY_CORE", registry + 0x160, 0xC0);
        DumpPointerBlock("REGISTRY_POSSIBLE_CURRENT_STORE", registry + 0x400, 0x200);

        var vectorCandidates = new List<(int Offset, long Begin, long End)>();
        var wide = ReadBytes(h, registry, 0x600);
        if (wide is not null)
        {
            for (var off = 0; off + 24 <= wide.Length; off += 8)
            {
                var b = BitConverter.ToInt64(wide, off);
                var e = BitConverter.ToInt64(wide, off + 8);
                var c = BitConverter.ToInt64(wide, off + 16);
                if (!PlausiblePointer(b) || !PlausiblePointer(e) || !PlausiblePointer(c)) continue;
                if (e < b || c < e) continue;
                var used = e - b;
                var cap = c - b;
                if (used <= 0 || used > 0x100000 || cap > 0x200000) continue;
                vectorCandidates.Add((off, b, e));
                Console.WriteLine($"REGISTRY_VECTOR_CANDIDATE object+0x{off:X} begin=0x{b:X} end=0x{e:X} cap=0x{c:X} used=0x{used:X}");
            }
        }

        static ulong MurmurHash64A(byte[] data, ulong seed)
        {
            const ulong m = 0xC6A4A7935BD1E995UL;
            const int r = 47;
            var h64 = seed ^ unchecked((ulong)data.Length * m);
            var blockCount = data.Length / 8;
            for (var i = 0; i < blockCount; i++)
            {
                var k = BitConverter.ToUInt64(data, i * 8);
                k = unchecked(k * m);
                k ^= k >> r;
                k = unchecked(k * m);
                h64 ^= k;
                h64 = unchecked(h64 * m);
            }

            var tail = blockCount * 8;
            for (var i = data.Length - 1; i >= tail; i--)
                h64 ^= (ulong)data[i] << ((i - tail) * 8);
            if (data.Length != tail) h64 = unchecked(h64 * m);
            h64 ^= h64 >> r;
            h64 = unchecked(h64 * m);
            h64 ^= h64 >> r;
            return h64;
        }

        var scanKeys = new[]
        {
            "DISPLAY",
            "use_dynamic_particle_culling2",
            "use_dynamic_resolution",
            "dynamic_resolution_fps",
            "screenspace_effects"
        };
        foreach (var candidate in vectorCandidates)
        {
            var size = candidate.End - candidate.Begin;
            if (size <= 0 || size > 0x20000) continue;
            var bytes = ReadBytes(h, candidate.Begin, (int)size);
            if (bytes is null) continue;
            foreach (var key in scanKeys)
            {
                var hashNeedle = BitConverter.GetBytes(MurmurHash64A(Encoding.Unicode.GetBytes(key), 0xDE59DBF86F8BD67CUL));
                var textNeedle = Encoding.Unicode.GetBytes(key);
                var hashHits = new List<int>();
                var textHits = new List<int>();
                for (var off = 0; off < bytes.Length; off++)
                {
                    if (off + hashNeedle.Length <= bytes.Length)
                    {
                        var ok = true;
                        for (var j = 0; j < hashNeedle.Length; j++)
                            if (bytes[off + j] != hashNeedle[j]) { ok = false; break; }
                        if (ok) hashHits.Add(off);
                    }
                    if (off + textNeedle.Length <= bytes.Length)
                    {
                        var ok = true;
                        for (var j = 0; j < textNeedle.Length; j++)
                            if (bytes[off + j] != textNeedle[j]) { ok = false; break; }
                        if (ok) textHits.Add(off);
                    }
                }
                if (hashHits.Count != 0 || textHits.Count != 0)
                    Console.WriteLine($"VECTOR_KEY_HIT object+0x{candidate.Offset:X} key={key} hashHits=[{string.Join(',', hashHits.Select(x => $"0x{x:X}"))}] textHits=[{string.Join(',', textHits.Select(x => $"0x{x:X}"))}]");
            }
        }

        var service = registry - 0x3F0;
        var currentConfig = Ptr(h, service + 0x3E8);
        Console.WriteLine($"SETTINGS_SERVICE service=0x{service:X} currentConfig@+0x3E8=0x{currentConfig:X}");

        const long DisplaySettingsWrapperRva = 0x4681940;
        var displaySettingsWrapper = moduleBase + DisplaySettingsWrapperRva;
        var displaySettingsManager = Ptr(h, displaySettingsWrapper + 0x8);
        var requestedDisplaySettings = PlausiblePointer(displaySettingsManager) ? displaySettingsManager + 0x8 : 0;
        var effectiveDisplaySettings = PlausiblePointer(displaySettingsManager) ? displaySettingsManager + 0xA8 : 0;
        var requestedDynamicCulling = PlausiblePointer(requestedDisplaySettings) ? ReadByte(h, requestedDisplaySettings + 0x5D) : null;
        var effectiveDynamicCulling = PlausiblePointer(effectiveDisplaySettings) ? ReadByte(h, effectiveDisplaySettings + 0x5D) : null;
        Console.WriteLine($"DISPLAY_SETTINGS_RUNTIME wrapper=0x{displaySettingsWrapper:X} manager=0x{displaySettingsManager:X} requested@+0x8=0x{requestedDisplaySettings:X} requestedCulling={(requestedDynamicCulling is byte rq ? $"0x{rq:X2}" : "<unreadable>")} effective@+0xA8=0x{effectiveDisplaySettings:X} effectiveCulling={(effectiveDynamicCulling is byte ef ? $"0x{ef:X2}" : "<unreadable>")} READ_ONLY");

        const long DynamicCullingRuntimeWrapperRva = 0x468C538;
        var dynamicCullingRuntimeWrapper = moduleBase + DynamicCullingRuntimeWrapperRva;
        var dynamicCullingRuntime = Ptr(h, dynamicCullingRuntimeWrapper + 0x8);
        var dynamicCullingMaster = PlausiblePointer(dynamicCullingRuntime) ? ReadByte(h, dynamicCullingRuntime + 0x108FC) : null;
        var dynamicCullingSink = PlausiblePointer(dynamicCullingRuntime) ? ReadByte(h, dynamicCullingRuntime + 0x108FD) : null;
        var f0Bytes = PlausiblePointer(dynamicCullingRuntime) ? ReadBytes(h, dynamicCullingRuntime + 0x108F0, 4) : null;
        var f4Bytes = PlausiblePointer(dynamicCullingRuntime) ? ReadBytes(h, dynamicCullingRuntime + 0x108F4, 4) : null;
        var f8Bytes = PlausiblePointer(dynamicCullingRuntime) ? ReadBytes(h, dynamicCullingRuntime + 0x108F8, 4) : null;
        float? targetFps = f0Bytes is { Length: 4 } ? BitConverter.ToSingle(f0Bytes, 0) : null;
        float? cullingAmount = f4Bytes is { Length: 4 } ? BitConverter.ToSingle(f4Bytes, 0) : null;
        float? previousCullingAmount = f8Bytes is { Length: 4 } ? BitConverter.ToSingle(f8Bytes, 0) : null;
        Console.WriteLine($"DYNAMIC_CULLING_RUNTIME wrapper=0x{dynamicCullingRuntimeWrapper:X} object=0x{dynamicCullingRuntime:X} target@+0x108F0={(targetFps is float tf ? tf.ToString("0.###") : "<unreadable>")} amount@+0x108F4={(cullingAmount is float ca ? ca.ToString("0.###") : "<unreadable>")} previous@+0x108F8={(previousCullingAmount is float pa ? pa.ToString("0.###") : "<unreadable>")} master@+0x108FC={(dynamicCullingMaster is byte master ? $"0x{master:X2}" : "<unreadable>")} sink@+0x108FD={(dynamicCullingSink is byte sink ? $"0x{sink:X2}" : "<unreadable>")} READ_ONLY");

        const long GraphicsRootRva = 0x455CDA8;
        var graphicsRootSlot = moduleBase + GraphicsRootRva;
        var graphicsRoot = Ptr(h, graphicsRootSlot);
        var graphicsObject = PlausiblePointer(graphicsRoot) ? Ptr(h, graphicsRoot + 0xC0) : 0;
        var graphicsVtable = PlausiblePointer(graphicsObject) ? Ptr(h, graphicsObject) : 0;
        Console.WriteLine($"GRAPHICS_CHAIN slot=0x{graphicsRootSlot:X} root=0x{graphicsRoot:X} object@+0xC0=0x{graphicsObject:X} vtable=0x{graphicsVtable:X}");
        if (PlausiblePointer(graphicsVtable))
        {
            for (var slot = 0; slot <= 0x90; slot += 8)
            {
                var fn = Ptr(h, graphicsVtable + slot);
                var rva = fn >= moduleBase ? fn - moduleBase : -1;
                Console.WriteLine($"  GRAPHICS_VFUNC slot=+0x{slot:X2} fn=0x{fn:X} rva={(rva >= 0 ? $"0x{rva:X}" : "<external>")}");
            }
        }

        void TraceSettingsObject(string label, long settingsObject)
        {
            if (!PlausiblePointer(settingsObject))
            {
                Console.WriteLine($"{label} unavailable");
                return;
            }

            var topBegin = Ptr(h, settingsObject + 0x188);
            var topEnd = Ptr(h, settingsObject + 0x190);
            Console.WriteLine($"{label}_TOP begin=0x{topBegin:X} end=0x{topEnd:X} used=0x{(topEnd > topBegin ? topEnd - topBegin : 0):X}");
            if (!PlausiblePointer(topBegin) || topEnd <= topBegin || topEnd - topBegin > 0x10000) return;
            var top = ReadBytes(h, topBegin, (int)(topEnd - topBegin));
            if (top is null) return;
            var displayHashLocal = MurmurHash64A(Encoding.Unicode.GetBytes("DISPLAY"), 0xDE59DBF86F8BD67CUL);
            long display = 0;
            for (var off = 0; off + 0x60 <= top.Length; off += 0x60)
            {
                if (BitConverter.ToUInt64(top, off) != displayHashLocal) continue;
                display = topBegin + off;
                Console.WriteLine($"{label}_DISPLAY entry=0x{display:X} offset=0x{off:X}");
                break;
            }
            if (display == 0) return;

            var nestedBegin = Ptr(h, display + 0x28);
            var nestedEnd = Ptr(h, display + 0x30);
            Console.WriteLine($"{label}_DISPLAY_SETTINGS begin=0x{nestedBegin:X} end=0x{nestedEnd:X} used=0x{(nestedEnd > nestedBegin ? nestedEnd - nestedBegin : 0):X}");
            if (!PlausiblePointer(nestedBegin) || nestedEnd <= nestedBegin || nestedEnd - nestedBegin > 0x20000) return;
            var nested = ReadBytes(h, nestedBegin, (int)(nestedEnd - nestedBegin));
            if (nested is null) return;
            var targetHashes = scanKeys.Skip(1).ToDictionary(
                key => MurmurHash64A(Encoding.Unicode.GetBytes(key), 0xDE59DBF86F8BD67CUL), key => key);
            for (var off = 0; off + 0x48 <= nested.Length; off += 0x48)
            {
                var hash = BitConverter.ToUInt64(nested, off);
                if (!targetHashes.TryGetValue(hash, out var key)) continue;
                var entry = nestedBegin + off;
                Console.WriteLine($"{label}_SETTING key={key} entry=0x{entry:X} offset=0x{off:X}");
                DumpPointerBlock($"{label}_{key}", entry, 0x48);
            }
        }

        TraceSettingsObject("CURRENT_CONFIG", currentConfig);

        var begin = Ptr(h, registry + 0x188);
        var end = Ptr(h, registry + 0x190);
        var capacity = Ptr(h, registry + 0x198);
        Console.WriteLine($"REGISTRY_RANGE begin=0x{begin:X} end=0x{end:X} capacity=0x{capacity:X} used=0x{(end > begin ? end - begin : 0):X}");
        if (PlausiblePointer(begin) && end > begin && end - begin <= 0x100000)
        {
            DumpPointerBlock("REGISTRY_RANGE_BEGIN", begin, (int)Math.Min(0x180, end - begin));
            if (end - begin > 0x180)
                DumpPointerBlock("REGISTRY_RANGE_TAIL", Math.Max(begin, end - 0x180), (int)Math.Min(0x180, end - begin));
            var region = ReadBytes(h, begin, (int)(end - begin));
            if (region is not null)
            {
                var targets = new[]
                {
                    "use_dynamic_particle_culling2",
                    "use_dynamic_resolution",
                    "dynamic_resolution_fps",
                    "screenspace_effects"
                };
                foreach (var key in targets)
                {
                    var hash = MurmurHash64A(Encoding.Unicode.GetBytes(key), 0xDE59DBF86F8BD67CUL);
                    var needle = BitConverter.GetBytes(hash);
                    var matches = new List<int>();
                    for (var off = 0; off + 8 <= region.Length; off++)
                    {
                        var ok = true;
                        for (var j = 0; j < 8; j++)
                            if (region[off + j] != needle[j]) { ok = false; break; }
                        if (ok) matches.Add(off);
                    }
                    Console.WriteLine($"REGISTRY_HASH key={key} hash=0x{hash:X16} topLevelMatches=[{string.Join(',', matches.Select(x => $"0x{x:X}"))}]");
                }

                var displayHash = MurmurHash64A(Encoding.Unicode.GetBytes("DISPLAY"), 0xDE59DBF86F8BD67CUL);
                long displayEntry = 0;
                for (var off = 0; off + 0x60 <= region.Length; off += 0x60)
                {
                    if (BitConverter.ToUInt64(region, off) == displayHash)
                    {
                        displayEntry = begin + off;
                        Console.WriteLine($"DISPLAY_GROUP entry=0x{displayEntry:X} offset=0x{off:X} hash=0x{displayHash:X16}");
                        break;
                    }
                }

                if (displayEntry != 0)
                {
                    var settingsBegin = Ptr(h, displayEntry + 0x28);
                    var settingsEnd = Ptr(h, displayEntry + 0x30);
                    var settingsCapacity = Ptr(h, displayEntry + 0x38);
                    Console.WriteLine($"DISPLAY_SETTINGS begin=0x{settingsBegin:X} end=0x{settingsEnd:X} capacity=0x{settingsCapacity:X} used=0x{(settingsEnd > settingsBegin ? settingsEnd - settingsBegin : 0):X}");
                    if (PlausiblePointer(settingsBegin) && settingsEnd > settingsBegin && settingsEnd - settingsBegin <= 0x20000)
                    {
                        var settings = ReadBytes(h, settingsBegin, (int)(settingsEnd - settingsBegin));
                        if (settings is not null)
                        {
                            const int settingStride = 0x48;
                            var targetHashes = targets.ToDictionary(
                                key => MurmurHash64A(Encoding.Unicode.GetBytes(key), 0xDE59DBF86F8BD67CUL),
                                key => key);
                            for (var off = 0; off + settingStride <= settings.Length; off += settingStride)
                            {
                                var hash = BitConverter.ToUInt64(settings, off);
                                if (!targetHashes.TryGetValue(hash, out var key)) continue;
                                var entry = settingsBegin + off;
                                Console.WriteLine($"DISPLAY_SETTING_MATCH key={key} entry=0x{entry:X} offset=0x{off:X} hash=0x{hash:X16}");
                                DumpPointerBlock($"DISPLAY_SETTING_{key}", entry, settingStride);
                            }
                        }
                    }
                }
            }
        }

        Console.WriteLine("DYNAMIC_CULLING_REGISTRY complete READ_ONLY");
    }

    private static long ResolveLocalPlayer(IntPtr h, long gameState, out long inGameState, out long areaInstance)
    {
        inGameState = 0;
        areaInstance = 0;
        var candidates = new List<long>(GameStateStateSlotCount + 1);
        var vecFirst = Ptr(h, gameState + GameStateCurrentStatePtr);
        if (vecFirst != 0)
        {
            var current = Ptr(h, vecFirst);
            if (current != 0) candidates.Add(current);
        }
        for (var i = 0; i < GameStateStateSlotCount; i++)
        {
            var igs = Ptr(h, gameState + GameStateStates + i * GameStateStateSlotStride);
            if (igs != 0) candidates.Add(igs);
        }
        foreach (var igs in candidates)
        {
            var area = Ptr(h, igs + InGameStateAreaInstanceData);
            if (area == 0) continue;
            var player = Ptr(h, area + AreaInstanceLocalPlayer);
            if (player == 0) continue;
            if (!ReadEntityMetadata(h, player).StartsWith("Metadata/", StringComparison.Ordinal)) continue;
            inGameState = igs;
            areaInstance = area;
            return player;
        }
        return 0;
    }

    private static string ReadEntityMetadata(IntPtr h, long entity)
    {
        var details = Ptr(h, entity + EntityEntityDetailsPtr);
        return details == 0 ? string.Empty : ReadStdWString(h, details + EntityDetailsName);
    }

    private static string ReadStdWString(IntPtr h, long address)
    {
        if (!TryReadInt(h, address + 0x10, out var len) || len <= 0 || len > 1024) return string.Empty;
        var charsAt = len < 8 ? address : Ptr(h, address);
        if (charsAt == 0) return string.Empty;
        var bytes = ReadBytes(h, charsAt, len * 2);
        return bytes is null ? string.Empty : Encoding.Unicode.GetString(bytes).TrimEnd('\0');
    }

    private static string ReadUtf8(IntPtr h, long address, int max)
    {
        var bytes = ReadBytes(h, address, max);
        if (bytes is null) return string.Empty;
        var zero = Array.IndexOf(bytes, (byte)0);
        if (zero < 0) zero = bytes.Length;
        return Encoding.UTF8.GetString(bytes, 0, zero);
    }

    private static List<long> ScanForGameStateSlots(IntPtr h, long textBase, int textSize)
    {
        const int chunkSize = 4 << 20;
        var overlap = GameStatePattern.Length - 1;
        var slots = new List<long>();
        var seen = new HashSet<long>();
        for (var offset = 0; offset < textSize; offset += chunkSize)
        {
            var size = Math.Min(chunkSize + overlap, textSize - offset);
            var buffer = ReadBytes(h, textBase + offset, size);
            if (buffer is null) continue;
            for (var i = 0; i + GameStatePattern.Length <= buffer.Length; i++)
            {
                if (!Matches(buffer, i)) continue;
                var disp = BitConverter.ToInt32(buffer, i + 3);
                var slot = textBase + offset + i + 7 + disp;
                if (seen.Add(slot)) slots.Add(slot);
            }
        }
        return slots;
    }

    private static List<int> ScanForEntityListOffsets(IntPtr h, long textBase, int textSize)
    {
        const int chunkSize = 4 << 20;
        var overlap = EntityListOffsetPattern.Length - 1;
        var result = new List<int>();
        var seen = new HashSet<int>();
        for (var offset = 0; offset < textSize; offset += chunkSize)
        {
            var size = Math.Min(chunkSize + overlap, textSize - offset);
            var buffer = ReadBytes(h, textBase + offset, size);
            if (buffer is null) continue;
            for (var i = 0; i + EntityListOffsetPattern.Length <= buffer.Length; i++)
            {
                var matches = true;
                for (var p = 0; p < EntityListOffsetPattern.Length; p++)
                {
                    if (EntityListOffsetPattern[p] is { } expected && buffer[i + p] != expected)
                    {
                        matches = false;
                        break;
                    }
                }
                if (!matches) continue;
                var disp = BitConverter.ToInt32(buffer, i + 3);
                if (disp is > 0 and < 0x10000 && seen.Add(disp)) result.Add(disp);
            }
        }
        return result;
    }

    private static bool Matches(byte[] buffer, int at)
    {
        for (var i = 0; i < GameStatePattern.Length; i++)
            if (GameStatePattern[i] is { } b && buffer[at + i] != b) return false;
        return true;
    }

    private static bool TryFindTextSection(IntPtr h, long moduleBase, out long textBase, out int textSize)
    {
        textBase = 0; textSize = 0;
        var header = ReadBytes(h, moduleBase, 0x2000);
        if (header is null || header.Length < 0x200 || header[0] != 'M' || header[1] != 'Z') return false;
        var pe = BitConverter.ToInt32(header, 0x3C);
        if (pe < 0 || BitConverter.ToUInt32(header, pe) != 0x00004550) return false;
        var sectionCount = BitConverter.ToUInt16(header, pe + 6);
        var optionalSize = BitConverter.ToUInt16(header, pe + 20);
        var sectionTable = pe + 24 + optionalSize;
        for (var i = 0; i < sectionCount; i++)
        {
            var off = sectionTable + i * 40;
            var name = Encoding.ASCII.GetString(header, off, 8).TrimEnd('\0');
            if (name != ".text") continue;
            textSize = BitConverter.ToInt32(header, off + 8);
            textBase = moduleBase + BitConverter.ToInt32(header, off + 12);
            return textSize > 0;
        }
        return false;
    }

    private static long Ptr(IntPtr h, long address)
    {
        return TryReadLong(h, address, out var value) && PlausiblePointer(value) ? value : 0;
    }

    private static bool PlausiblePointer(long p)
    {
        var u = unchecked((ulong)p);
        return u is >= 0x10000 and <= 0x7FFFFFFFFFFF;
    }

    private static bool TryReadLong(IntPtr h, long address, out long value)
    {
        value = 0; var b = ReadBytes(h, address, 8); if (b is null) return false; value = BitConverter.ToInt64(b); return true;
    }

    private static bool TryReadInt(IntPtr h, long address, out int value)
    {
        value = 0; var b = ReadBytes(h, address, 4); if (b is null) return false; value = BitConverter.ToInt32(b); return true;
    }

    private static byte? ReadByte(IntPtr h, long address)
    {
        var b = ReadBytes(h, address, 1); return b is null ? null : b[0];
    }

    private static byte[]? ReadBytes(IntPtr h, long address, int size)
    {
        if (size <= 0) return null;
        var buffer = new byte[size];
        if (!ReadProcessMemory(h, new IntPtr(address), buffer, (UIntPtr)size, out var read)) return null;
        return read.ToUInt64() == (ulong)size ? buffer : null;
    }
}
