using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using RuneRewardScanner;

internal static class Program
{
    private const uint PROCESS_VM_READ = 0x0010;
    private const uint PROCESS_QUERY_INFORMATION = 0x0400;

    private const int GameStateCurrentStatePtr = 0x08;
    private const int GameStateStates = 0x48;
    private const int GameStateStateSlotStride = 0x10;
    private const int GameStateStateSlotCount = 12;
    private const int InGameStateAreaInstanceData = 0x290;

    private const int AreaInstanceLocalPlayer = 0x5C0;
    private const int AreaInstanceAwakeEntities = 0x6E0;
    private const int AreaInstanceSleepingEntities = 0x6F0;
    private const int AreaInstanceCurrentAreaLevel = 0x0C4;

    private const int EntityDetailsPtr = 0x08;
    private const int EntityComponentList = 0x10;
    private const int EntityDetailsName = 0x08;
    private const int EntityDetailsComponentLookupPtr = 0x28;
    private const int ComponentLookupBucket = 0x28;
    private const int ComponentLookupEntryStride = 0x10;

    private const int StdMapNodeLeft = 0x00;
    private const int StdMapNodeRight = 0x10;
    private const int StdMapNodeIsNil = 0x19;
    private const int StdMapNodeValueEntityPtr = 0x28;

    private const int StateMachineListenerVec = 0x20;
    private const int RuneStationOwner = 0x10;
    private const int RuneStationAnchorRef = 0x28;
    private const int RuneStationAnchorHolder = 0x30;
    private const int RuneStationHoleCount = 0x38;
    private const int RuneStationAnchorPos = 0x3C;
    private const int RuneStationListenerSub = 0xA0;
    private const int RuneStationRuneStride = 0x68;
    private const int RuneStationRuneCount = 34;
    private const int MinimapIconCompletedState = 0x10;
    private const int RenderCurrentWorldPosition = 0x138;
    private const float WorldToGridRatio = 250f / 23f;

    private const string MonolithMetadata = "Metadata/MiscellaneousObjects/Expedition2/Expedition2Encounter";

    private static readonly byte?[] GameStatePattern =
        { 0x48, 0x39, 0x2D, null, null, null, null, 0x0F, 0x85 };

    private sealed record ComponentInfo(string Name, int Index, long Address);
    private readonly record struct MonolithState(bool Resolved, int HoleCount, int AnchorIdx, int AnchorPos, bool IsUnique, bool Collected);
    private readonly record struct EntityPosition(bool Valid, float WorldX, float WorldY, float WorldZ, float GridX, float GridY);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr OpenProcess(uint access, bool inheritHandle, uint processId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ReadProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr size, out UIntPtr read);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool CloseHandle(IntPtr handle);

    [STAThread]
    private static int Main(string[] args)
    {
        try
        {
            if (args.Any(a => a.Equals("--gui", StringComparison.OrdinalIgnoreCase)))
                return RuneScannerGui.Run();
            if (args.Any(a => a.Equals("--gui-smoke", StringComparison.OrdinalIgnoreCase)))
                return RuneScannerGui.SmokeTestAsync().GetAwaiter().GetResult();
            var catalogPath = Path.Combine(AppContext.BaseDirectory, "data", "expedition2_recipes.json");
            if (!File.Exists(catalogPath))
            {
                Console.Error.WriteLine($"Catalog not found: {catalogPath}");
                return 2;
            }

            var catalog = RuneCatalog.Load(catalogPath);

            if (args.Any(a => a.Equals("--self-test", StringComparison.OrdinalIgnoreCase)))
                return RunSelfTest(catalog);

            if (args.Length > 0 && args[0].Equals("prices", StringComparison.OrdinalIgnoreCase))
            {
                var itemName = args.Length > 1 ? string.Join(' ', args.Skip(1)) : "Cyclonic Alloy";
                return RunPriceTest(itemName);
            }

            int? requestedPid = null;
            foreach (var arg in args)
            {
                if (int.TryParse(arg, out var parsedPid) && parsedPid > 0)
                {
                    requestedPid = parsedPid;
                    break;
                }
            }

            return ScanOnce(catalog, requestedPid);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"RUNE_SCANNER FAIL {ex.GetType().Name}: {ex.Message}");
            return 1;
        }
    }

    private static int RunSelfTest(RuneCatalog catalog)
    {
        var failures = new List<string>();
        if (catalog.RecipeCount <= 0) failures.Add("catalog has no recipes");
        if (catalog.RuneCount <= 0) failures.Add("catalog has no rune names");
        if (string.IsNullOrWhiteSpace(catalog.RuneName(12)) || catalog.RuneName(12) == "#12")
            failures.Add("rune index 12 name missing");

        var uniqueOffers = catalog.Offers(-1, -1, 16, true, 0);
        if (uniqueOffers.Count <= 0) failures.Add("anchorless/unique offer rule returned no rows");
        if (uniqueOffers.Any(o => o.Size <= 0 || o.Size > 16)) failures.Add("unique offer returned invalid recipe size");

        if (failures.Count > 0)
        {
            foreach (var failure in failures) Console.Error.WriteLine($"SELFTEST FAIL: {failure}");
            return 1;
        }

        Console.WriteLine($"RUNE_SCANNER_SELFTEST=PASS recipes={catalog.RecipeCount} runes={catalog.RuneCount} rune12={catalog.RuneName(12)} uniqueOffers={uniqueOffers.Count}");
        return 0;
    }

    private static int RunPriceTest(string itemName)
    {
        var cachePath = Path.Combine(AppContext.BaseDirectory, "cache", "prices.json");
        var prices = new PriceResolver(cachePath);
        prices.RefreshAsync().GetAwaiter().GetResult();
        Console.WriteLine($"PRICE_REFRESH=PASS league={prices.League} items={prices.Count} exPerDivine={prices.ExPerDivine:0.####} updatedUtc={prices.UpdatedUtc:O}");

        var price = prices.TryByName(itemName);
        if (price is null)
        {
            Console.WriteLine($"PRICE_LOOKUP item={itemName} result=N/A");
            return 0;
        }

        Console.WriteLine($"PRICE_LOOKUP item={price.Value.Name} each={prices.Format(price.Value.ExaltedEach)} rawEx={price.Value.ExaltedEach:0.####} volume={price.Value.Volume:0.##} category={price.Value.Category}");
        return 0;
    }

    private static int ScanOnce(RuneCatalog catalog, int? requestedPid)
    {
        using var process = ResolveProcess(requestedPid);
        if (process is null)
        {
            Console.Error.WriteLine("PathOfExileSteam.exe is not running.");
            return 3;
        }

        var h = OpenProcess(PROCESS_VM_READ | PROCESS_QUERY_INFORMATION, false, (uint)process.Id);
        if (h == IntPtr.Zero)
        {
            var code = Marshal.GetLastWin32Error();
            Console.Error.WriteLine($"OpenProcess failed: {code} {new Win32Exception(code).Message}");
            return 4;
        }

        try
        {
            var prices = new PriceResolver(Path.Combine(AppContext.BaseDirectory, "cache", "prices.json"));
            if (prices.Count > 0)
                Console.WriteLine($"PRICE_CACHE loaded=true league={prices.League} items={prices.Count} updatedUtc={prices.UpdatedUtc:O}");
            else
                Console.WriteLine("PRICE_CACHE loaded=false hint=run 'prices' once to populate market values");

            var module = process.MainModule ?? throw new InvalidOperationException("Main module unavailable.");
            var moduleBase = module.BaseAddress.ToInt64();
            if (!TryFindTextSection(h, moduleBase, out var textBase, out var textSize))
                throw new InvalidOperationException(".text section unavailable.");

            var slots = ScanForGameStateSlots(h, textBase, textSize);
            Console.WriteLine($"RUNE_SCANNER READY pid={process.Id} module=0x{moduleBase:X} gameStateCandidates={slots.Count} mode=READ_ONLY");

            foreach (var slot in slots)
            {
                var gameState = Ptr(h, slot);
                if (gameState == 0) continue;
                var localPlayer = ResolveLocalPlayer(h, gameState, out var inGameState, out var areaInstance);
                if (localPlayer == 0) continue;

                TryReadInt(h, areaInstance + AreaInstanceCurrentAreaLevel, out var areaLevel);
                var awake = EnumerateEntityMap(h, areaInstance + AreaInstanceAwakeEntities);
                var sleeping = EnumerateEntityMap(h, areaInstance + AreaInstanceSleepingEntities);
                var all = awake.Concat(sleeping).Distinct().ToList();

                var monoliths = all
                    .Where(entity => ReadEntityMetadata(h, entity).Equals(MonolithMetadata, StringComparison.Ordinal))
                    .ToList();

                Console.WriteLine($"area=0x{areaInstance:X} inGameState=0x{inGameState:X} areaLevel={areaLevel} awake={awake.Count} sleeping={sleeping.Count} totalUnique={all.Count} monoliths={monoliths.Count}");

                var resolvedCount = 0;
                var unresolvedCount = 0;
                foreach (var device in monoliths)
                {
                    var state = ReadMonolith(h, device);
                    if (!state.Resolved)
                    {
                        unresolvedCount++;
                        Console.WriteLine($"MONOLITH entity=0x{device:X} resolved=false collected={state.Collected}");
                        continue;
                    }

                    resolvedCount++;
                    var anchorName = state.IsUnique || state.AnchorIdx < 0
                        ? "<unique/no-anchor>"
                        : catalog.RuneName(state.AnchorIdx);
                    var anchorText = state.IsUnique || state.AnchorIdx < 0
                        ? anchorName
                        : $"{state.AnchorIdx} {anchorName}";
                    var offers = catalog.Offers(state.AnchorIdx, state.AnchorPos, state.HoleCount, state.IsUnique, areaLevel);
                    var position = ReadEntityPosition(h, device);
                    var positionText = position.Valid
                        ? $"world=({position.WorldX:0.##},{position.WorldY:0.##},{position.WorldZ:0.##}) grid=({position.GridX:0.##},{position.GridY:0.##})"
                        : "position=N/A";

                    Console.WriteLine($"MONOLITH entity=0x{device:X} holes={state.HoleCount} anchor={anchorText} anchorPos={state.AnchorPos} unique={state.IsUnique} collected={state.Collected} offers={offers.Count} {positionText}");
                    var guiOffers = new List<GuiOffer>(offers.Count);
                    foreach (var offer in offers)
                    {
                        var reward = string.IsNullOrWhiteSpace(offer.Name) ? "<description-only>" : $"{offer.Count}x {offer.Name}";
                        var description = string.IsNullOrWhiteSpace(offer.Description) ? string.Empty : offer.Description;
                        var market = prices.TryByName(offer.Name);
                        var totalEx = market?.Total(offer.Count);
                        var priceText = market is null
                            ? "N/A"
                            : $"{prices.Format(totalEx!.Value)} ({prices.Format(market.Value.ExaltedEach)} each)";
                        Console.WriteLine($"  OFFER {reward} | price={priceText} | size={offer.Size} | runes={offer.Runes}{(description.Length == 0 ? string.Empty : $" | {description}")}");
                        guiOffers.Add(new GuiOffer(reward, offer.Name, offer.Count, totalEx, priceText, offer.Size, offer.Runes, description));
                    }

                    var best = guiOffers
                        .Where(o => o.PriceEx.HasValue)
                        .OrderByDescending(o => o.PriceEx!.Value)
                        .FirstOrDefault();
                    var summary = new GuiMonolithSummary(
                        $"0x{device:X}", state.HoleCount, state.AnchorIdx, anchorName, state.AnchorPos,
                        state.IsUnique, state.Collected,
                        position.Valid, position.WorldX, position.WorldY, position.WorldZ, position.GridX, position.GridY,
                        guiOffers,
                        best?.RewardText ?? "N/A", best?.PriceEx, best?.PriceText ?? "N/A");
                    Console.WriteLine("GUI_JSON " + JsonSerializer.Serialize(summary));
                }

                Console.WriteLine($"RUNE_SCANNER PASS reader_ok=true monoliths={monoliths.Count} resolved={resolvedCount} unresolved={unresolvedCount} catalogRecipes={catalog.RecipeCount}");
                return 0;
            }

            Console.Error.WriteLine("RUNE_SCANNER FAIL reader_ok=false reason=no-valid-ingame-state");
            return 5;
        }
        finally
        {
            CloseHandle(h);
        }
    }

    private static Process? ResolveProcess(int? requestedPid)
    {
        if (requestedPid is int pid)
        {
            try
            {
                var p = Process.GetProcessById(pid);
                return p.ProcessName.Equals("PathOfExileSteam", StringComparison.OrdinalIgnoreCase) ? p : null;
            }
            catch { return null; }
        }

        return Process.GetProcessesByName("PathOfExileSteam")
            .OrderByDescending(p => !string.IsNullOrWhiteSpace(p.MainWindowTitle))
            .FirstOrDefault();
    }

    private static MonolithState ReadMonolith(IntPtr h, long device)
    {
        var collected = false;
        var icon = ResolveComponent(h, device, "MinimapIcon");
        if (icon != 0 && TryReadInt(h, icon + MinimapIconCompletedState, out var completed))
            collected = completed != 0;

        var fail = new MonolithState(false, 0, -1, -1, false, collected);
        var stateMachine = ResolveComponent(h, device, "StateMachine");
        if (stateMachine == 0) return fail;

        var first = Ptr(h, stateMachine + StateMachineListenerVec);
        if (first == 0 || !TryReadLong(h, stateMachine + StateMachineListenerVec + 8, out var last)) return fail;
        var count = (last - first) / 8;
        if (count is <= 0 or > 256) return fail;

        long station = 0;
        for (long i = 0; i < count; i++)
        {
            var node = Ptr(h, first + i * 8);
            if (node == 0) continue;
            var sub = Ptr(h, node);
            if (sub == 0) continue;
            var candidate = sub - RuneStationListenerSub;
            if (!PlausiblePointer(candidate)) continue;
            if (Ptr(h, candidate + RuneStationOwner) == device)
            {
                station = candidate;
                break;
            }
        }
        if (station == 0) return fail;

        if (!TryReadInt(h, station + RuneStationHoleCount, out var holes) || holes is <= 0 or > 16) return fail;
        TryReadInt(h, station + RuneStationAnchorPos, out var anchorPos);

        var rowPtr = Ptr(h, station + RuneStationAnchorRef);
        if (rowPtr == 0)
            return new MonolithState(true, holes, -1, -1, true, collected);

        var holder = Ptr(h, station + RuneStationAnchorHolder);
        var tableHolder = holder == 0 ? 0 : Ptr(h, holder + 0x28);
        if (tableHolder == 0 || !TryReadLong(h, tableHolder, out var tableBase) || tableBase == 0)
            return new MonolithState(true, holes, -1, anchorPos, false, collected);

        var delta = rowPtr - tableBase;
        var anchorIdx = delta >= 0 && delta % RuneStationRuneStride == 0
            ? (int)(delta / RuneStationRuneStride)
            : -1;
        if (anchorIdx < 0 || anchorIdx >= RuneStationRuneCount) anchorIdx = -1;

        return new MonolithState(true, holes, anchorIdx, anchorPos, false, collected);
    }

    private static long ResolveComponent(IntPtr h, long entity, string wanted)
        => EnumerateComponents(h, entity)
            .FirstOrDefault(c => c.Name.Equals(wanted, StringComparison.Ordinal))?.Address ?? 0;

    private static EntityPosition ReadEntityPosition(IntPtr h, long entity)
    {
        var render = ResolveComponent(h, entity, "Render");
        if (render == 0) return default;
        var bytes = ReadBytes(h, render + RenderCurrentWorldPosition, 12);
        if (bytes is null) return default;

        var x = BitConverter.ToSingle(bytes, 0);
        var y = BitConverter.ToSingle(bytes, 4);
        var z = BitConverter.ToSingle(bytes, 8);
        if (!float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z)) return default;
        return new EntityPosition(true, x, y, z, x / WorldToGridRatio, y / WorldToGridRatio);
    }

    private static List<ComponentInfo> EnumerateComponents(IntPtr h, long entity)
    {
        var result = new List<ComponentInfo>();
        var details = Ptr(h, entity + EntityDetailsPtr);
        if (details == 0) return result;
        var lookup = Ptr(h, details + EntityDetailsComponentLookupPtr);
        if (lookup == 0) return result;

        if (!TryReadLong(h, entity + EntityComponentList, out var compFirst)) return result;
        if (!TryReadLong(h, entity + EntityComponentList + 8, out var compLast)) return result;
        var compCount = (compLast - compFirst) / 8;
        if (!PlausiblePointer(compFirst) || compCount is <= 0 or > 512) return result;

        var bucketFirst = Ptr(h, lookup + ComponentLookupBucket);
        var bucketLast = Ptr(h, lookup + ComponentLookupBucket + 8);
        var entries = (bucketLast - bucketFirst) / ComponentLookupEntryStride;
        if (!PlausiblePointer(bucketFirst) || entries is <= 0 or > 512) return result;

        var byIndex = new Dictionary<int, string>();
        for (long i = 0; i < entries; i++)
        {
            var entry = bucketFirst + i * ComponentLookupEntryStride;
            var namePtr = Ptr(h, entry);
            if (namePtr == 0 || !TryReadInt(h, entry + 8, out var index)) continue;
            if (index < 0 || index >= compCount) continue;
            var name = ReadUtf8(h, namePtr, 64);
            if (!string.IsNullOrWhiteSpace(name)) byIndex[index] = name;
        }

        foreach (var pair in byIndex.OrderBy(p => p.Key))
        {
            var address = Ptr(h, compFirst + pair.Key * 8L);
            if (address != 0) result.Add(new ComponentInfo(pair.Value, pair.Key, address));
        }
        return result;
    }

    private static List<long> EnumerateEntityMap(IntPtr h, long mapAddress)
    {
        var result = new List<long>();
        var head = Ptr(h, mapAddress);
        if (head == 0) return result;

        var queue = new Queue<long>();
        var visited = new HashSet<long>();
        var root = Ptr(h, head + StdMapNodeParentOffset());
        if (root != 0 && root != head) queue.Enqueue(root);

        while (queue.Count > 0 && visited.Count < 8192)
        {
            var node = queue.Dequeue();
            if (!PlausiblePointer(node) || node == head || !visited.Add(node)) continue;
            var nil = ReadByte(h, node + StdMapNodeIsNil);
            if (nil is null || nil.Value != 0) continue;

            var entity = Ptr(h, node + StdMapNodeValueEntityPtr);
            if (entity != 0 && ReadEntityMetadata(h, entity).StartsWith("Metadata/", StringComparison.Ordinal))
                result.Add(entity);

            var left = Ptr(h, node + StdMapNodeLeft);
            var right = Ptr(h, node + StdMapNodeRight);
            if (left != 0 && left != head) queue.Enqueue(left);
            if (right != 0 && right != head) queue.Enqueue(right);
        }

        return result;
    }

    private static int StdMapNodeParentOffset() => 0x08;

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

        foreach (var igs in candidates.Distinct())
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
        var details = Ptr(h, entity + EntityDetailsPtr);
        return details == 0 ? string.Empty : ReadStdWString(h, details + EntityDetailsName);
    }

    private static string ReadStdWString(IntPtr h, long address)
    {
        if (!TryReadInt(h, address + 0x10, out var length) || length <= 0 || length > 1024) return string.Empty;
        var charsAt = length < 8 ? address : Ptr(h, address);
        if (charsAt == 0) return string.Empty;
        var bytes = ReadBytes(h, charsAt, length * 2);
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
                var displacement = BitConverter.ToInt32(buffer, i + 3);
                var slot = textBase + offset + i + 7 + displacement;
                if (seen.Add(slot)) slots.Add(slot);
            }
        }
        return slots;
    }

    private static bool Matches(byte[] buffer, int at)
    {
        for (var i = 0; i < GameStatePattern.Length; i++)
            if (GameStatePattern[i] is { } expected && buffer[at + i] != expected) return false;
        return true;
    }

    private static bool TryFindTextSection(IntPtr h, long moduleBase, out long textBase, out int textSize)
    {
        textBase = 0;
        textSize = 0;
        var header = ReadBytes(h, moduleBase, 0x2000);
        if (header is null || header.Length < 0x200 || header[0] != 'M' || header[1] != 'Z') return false;
        var pe = BitConverter.ToInt32(header, 0x3C);
        if (pe < 0 || pe + 24 >= header.Length || BitConverter.ToUInt32(header, pe) != 0x00004550) return false;
        var sectionCount = BitConverter.ToUInt16(header, pe + 6);
        var optionalSize = BitConverter.ToUInt16(header, pe + 20);
        var sectionTable = pe + 24 + optionalSize;

        for (var i = 0; i < sectionCount; i++)
        {
            var off = sectionTable + i * 40;
            if (off + 40 > header.Length) break;
            var name = Encoding.ASCII.GetString(header, off, 8).TrimEnd('\0');
            if (name != ".text") continue;
            textSize = BitConverter.ToInt32(header, off + 8);
            textBase = moduleBase + BitConverter.ToInt32(header, off + 12);
            return textSize > 0;
        }
        return false;
    }

    private static long Ptr(IntPtr h, long address)
        => TryReadLong(h, address, out var value) && PlausiblePointer(value) ? value : 0;

    private static bool PlausiblePointer(long pointer)
    {
        var value = unchecked((ulong)pointer);
        return value is >= 0x10000 and <= 0x7FFFFFFFFFFF;
    }

    private static bool TryReadLong(IntPtr h, long address, out long value)
    {
        value = 0;
        var bytes = ReadBytes(h, address, 8);
        if (bytes is null) return false;
        value = BitConverter.ToInt64(bytes, 0);
        return true;
    }

    private static bool TryReadInt(IntPtr h, long address, out int value)
    {
        value = 0;
        var bytes = ReadBytes(h, address, 4);
        if (bytes is null) return false;
        value = BitConverter.ToInt32(bytes, 0);
        return true;
    }

    private static byte? ReadByte(IntPtr h, long address)
    {
        var bytes = ReadBytes(h, address, 1);
        return bytes is null ? null : bytes[0];
    }

    private static byte[]? ReadBytes(IntPtr h, long address, int size)
    {
        if (size <= 0) return null;
        var buffer = new byte[size];
        if (!ReadProcessMemory(h, new IntPtr(address), buffer, (UIntPtr)size, out var read)) return null;
        return read.ToUInt64() == (ulong)size ? buffer : null;
    }
}
