using MlssStudio.Core.IO;
using MlssStudio.Core.Models;
using MlssStudio.Core.Profiles;
using MlssStudio.Core.Repositories;

namespace MlssStudio.Core.Services;

public sealed class RoomSessionService : IRoomSessionService
{
    private static readonly GameProfile[] SupportedProfiles =
    [
        MlssUsA88EProfile.Instance
    ];

    private readonly IRoomRepository _roomRepository;
    private readonly IWarpRepository _warpRepository;
    private readonly IRoomMapService _roomMapService;
    private readonly IRoomSolidityService _roomSolidityService;
    private readonly ITileModMetadataService _tileModMetadataService;

    public RoomSessionService(
        IRoomRepository roomRepository,
        IWarpRepository warpRepository,
        IRoomMapService roomMapService,
        IRoomSolidityService roomSolidityService,
        ITileModMetadataService tileModMetadataService)
    {
        _roomRepository = roomRepository;
        _warpRepository = warpRepository;
        _roomMapService = roomMapService;
        _roomSolidityService = roomSolidityService;
        _tileModMetadataService = tileModMetadataService;
    }

    public RoomSession Open(string romPath)
    {
        var document = RomDocument.Load(romPath);
        var profile = ResolveProfile(document.OriginalBytes.Span);

        var accessor = new RomAccessor(document.CloneOriginalBytes());
        var rooms = _roomRepository.LoadRoomRecords(accessor, profile);
        var roomNames = _roomRepository.LoadRoomNames(accessor, profile);
        var mapLocations = _roomRepository.LoadMapLocations(accessor, profile);
        var layerRefs = _roomRepository.LoadLayerReferences(accessor, profile);
        var warps = _warpRepository.LoadWarps(accessor, profile, rooms);
        var solidityMaps = _roomSolidityService.LoadSolidityMaps(accessor, profile, layerRefs);
        var tileModMetadata = _tileModMetadataService.LoadTileModMetadataByIndex(accessor, profile, rooms.Select(r => r.TileModsIndex).ToArray());
        var layerMaps = _roomMapService.LoadLayerMaps(accessor, profile, layerRefs);

        var state = new RoomModuleState
        {
            Rooms = rooms,
            RoomNames = roomNames,
            MapLocations = mapLocations,
            LayerReferences = layerRefs,
            RoomWarps = warps,
            RoomSolidityMaps = solidityMaps,
            TileModMetadataByIndex = tileModMetadata,
            LayerMaps = layerMaps
        };

        return new RoomSession
        {
            Document = document,
            Profile = profile,
            State = state,
            LastSavedBytes = document.CloneOriginalBytes()
        };
    }

    public byte[] ComposeRomBytes(RoomSession session)
    {
        var output = session.Document.CloneOriginalBytes();
        var accessor = new RomAccessor(output);

        _roomRepository.SaveRoomRecords(accessor, session.Profile, session.State.Rooms);
        _roomRepository.SaveRoomNames(accessor, session.State.RoomNames);
        _roomRepository.SaveMapLocations(accessor, session.Profile, session.State.MapLocations);
        _roomRepository.SaveLayerReferences(accessor, session.Profile, session.State.LayerReferences);
        _warpRepository.SaveWarps(accessor, session.Profile, session.State.RoomWarps);
        _roomSolidityService.SaveSolidityMaps(accessor, session.State.RoomSolidityMaps);
        _roomMapService.SaveLayerMaps(accessor, session.State.LayerMaps);

        return output;
    }

    public bool IsDirty(RoomSession session)
    {
        var bytes = ComposeRomBytes(session);
        return !bytes.AsSpan().SequenceEqual(session.LastSavedSpan);
    }

    public void Save(RoomSession session, string? outputPath = null)
    {
        var bytes = ComposeRomBytes(session);
        session.Document.SaveTransactional(bytes, outputPath);
        session.LastSavedBytes = bytes;
        foreach (var map in session.State.LayerMaps.Values)
        {
            map.CommitSavedBytes(map.EncodeRawBytes());
        }
    }

    private static GameProfile ResolveProfile(ReadOnlySpan<byte> bytes)
    {
        foreach (var profile in SupportedProfiles)
        {
            if (profile.IsSupportedRom(bytes))
            {
                return profile;
            }
        }

        throw new NotSupportedException("Unsupported ROM profile. Expected Mario & Luigi Superstar Saga (USA, A88E).");
    }
}
