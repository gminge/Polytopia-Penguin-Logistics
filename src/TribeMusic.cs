using System.Runtime.InteropServices;
using HarmonyLib;
using UnityEngine.Bindings;
using PolytopiaBackendBase.Common;
using UnityEngine;

namespace PenguinLogistics;

internal static class TribeMusic
{
    private static byte[]? themeBytes;
    private static AudioClip? theme;
    private static bool failed;

    internal static void RegisterTheme()
    {
        // GameData runs after all scripts are loaded, regardless of ZIP entry order.
        PolyMod.Loader.AddFileHandler(PolyMod.Loader.FileLoadStage.GameData, @"^Neon-Dispatch\.wav$", context =>
        {
            if (context.mod.id == "penguin_logistics") themeBytes = context.file.bytes;
        });
    }

    // PolyMod 2.0 does not decode WAVs. Supply the clip and let the game's
    // tribe music channel handle volume, transitions and the player's settings.
    [HarmonyPrefix, HarmonyPriority(Priority.First)]
    [HarmonyPatch(typeof(MusicData), nameof(MusicData.GetMusicAudioClip))]
    private static bool Resolve(TribeType type, ref AudioClip __result)
    {
        if (failed || themeBytes == null || !TribeMenu.Penguin(type)) return true;
        try
        {
            if (theme == null) theme = LoadTheme(themeBytes);
            __result = theme;
            return false;
        }
        catch (Exception error)
        {
            failed = true;
            Debug.LogWarning($"Penguin Logistics could not load Neon Dispatch: {error.Message}");
            return true;
        }
    }

    // Each scene owns a new tribe channel. The game can fade it down again
    // after dismissing the welcome dialog or changing the audio settings.
    private static int frames;

    [HarmonyPostfix, HarmonyPatch(typeof(GameManager), nameof(GameManager.Update))]
    private static void SyncTheme()
    {
        const AudioManager.AudioSourceTypes channel = AudioManager.AudioSourceTypes.TribeMusic;
        if (failed || themeBytes == null || ++frames < 10) return;
        frames = 0;
        if (MapRenderer.Current == null || GameManager.GameState == null) return;
        var player = GameManager.LocalPlayer;
        if (player == null) return;
        bool play = TribeMenu.Penguin(player.tribe) && AudioManager.ShouldPlayTribeMusic();
        if (!play && theme == null) return;
        var source = AudioManager.GetAudioSource(channel);
        if (source == null) return;
        if (!play)
        {
            if (source.clip == theme && source.isPlaying) source.Pause();
            return;
        }

        if (theme == null) AudioManager.GetTribeMusic(player.tribe);
        if (theme == null) return;
        if (source.clip != theme) source.clip = theme;
        if (!source.isPlaying)
        {
            source.Play();
            AudioManager.FadeAudioSource(channel, 0.8f);
        }
        else if (source.volume == 0f) AudioManager.FadeAudioSource(channel, 0.8f);
    }

    private static unsafe AudioClip LoadTheme(byte[] wav)
    {
        using var stream = new MemoryStream(wav, writable: false);
        using var reader = new BinaryReader(stream);
        // The packaged master is a stereo PCM16 WAV with a standard 44-byte header.
        stream.Position = 12;
        if (reader.ReadUInt32() != 0x20746D66 || reader.ReadInt32() != 16 ||
            reader.ReadInt16() != 1 || reader.ReadInt16() != 2 || reader.ReadInt32() != 48000)
            throw new InvalidDataException("Expected 48 kHz stereo PCM");
        stream.Position = 34;
        if (reader.ReadInt16() != 16 || reader.ReadUInt32() != 0x61746164)
            throw new InvalidDataException("Expected 16-bit WAV data");
        int bytes = reader.ReadInt32();
        if (bytes <= 0 || bytes % 4 != 0 || bytes != stream.Length - stream.Position)
            throw new InvalidDataException("Invalid WAV data length");

        int frames = bytes / 4;
        var clip = AudioClip.Construct_Internal();
        try
        {
            // Unity 6's generated IL2CPP wrappers cannot marshal ReadOnlySpan
            // through CoreCLR. Pass the same pinned spans to the Unity bindings.
            var handle = UnityEngine.Object.MarshalledUnityObject.MarshalNotNull(clip);
            const string title = "Neon Dispatch";
            fixed (char* ptr = title)
            {
                var name = new ManagedSpanWrapper(ptr, title.Length);
                AudioClip.CreateUserSound_Injected(handle, ref name, frames, 2, 48000, false);
            }

            // SetData offsets are stereo frames. Reuse a single buffer across blocks.
            const int block = 24000;
            var pcm = new byte[block * 4];
            var samples = new float[block * 2];
            for (int offset = 0; offset < frames; offset += block)
            {
                int count = Math.Min(block, frames - offset);
                if (reader.Read(pcm, 0, count * 4) != count * 4) throw new EndOfStreamException();
                var input = MemoryMarshal.Cast<byte, short>(pcm.AsSpan());
                var output = samples.AsSpan(0, count * 2);
                for (int i = 0; i < output.Length; i++) output[i] = input[i] / 32768f;
                fixed (float* ptr = output)
                {
                    var buffer = new ManagedSpanWrapper(ptr, output.Length);
                    if (!AudioClip.SetData_Injected(handle, ref buffer, offset))
                        throw new InvalidOperationException("SetData failed");
                }
            }
            return clip;
        }
        catch
        {
            UnityEngine.Object.Destroy(clip);
            throw;
        }
    }
}
