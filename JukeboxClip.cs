using System.Text;
using Keen.VRage.Library.Mathematics;

namespace SE2Jukebox;

/// <summary>The record changer's movements, as written by Art\build_jukebox.py: for every frame, where each bone puts its part of the model.</summary>
public sealed class JukeboxClip
{
    private const int Numbers = 12;   // three rows of a matrix: turn and size, then the place

    private readonly Dictionary<string, (int Frames, float[] Data)> _clips = new();
    private float _fps;
    public int Bones { get; private set; }

    public static JukeboxClip Read(string file)
    {
        using var f = new BinaryReader(File.OpenRead(file));
        int bones = f.ReadInt32(), clips = f.ReadInt32();
        if (bones is < 1 or > 255 || clips is < 1 or > 20)
            throw new InvalidDataException($"{Path.GetFileName(file)} is not an animation file.");
        var k = new JukeboxClip { Bones = bones, _fps = f.ReadSingle() };
        for (int c = 0; c < clips; c++)
        {
            var name = Encoding.UTF8.GetString(f.ReadBytes(f.ReadInt32()));
            int frames = f.ReadInt32();
            var data = new float[frames * bones * Numbers];
            var bytes = f.ReadBytes(data.Length * 4);
            if (frames < 2 || bytes.Length != data.Length * 4)
                throw new InvalidDataException($"{Path.GetFileName(file)} is cut short.");
            Buffer.BlockCopy(bytes, 0, data, 0, bytes.Length);
            k._clips[name] = (frames, data);
        }
        return k;
    }

    /// <summary>How long a clip takes, in seconds.</summary>
    public float Length(string clip) => (_clips[clip].Frames - 1) / _fps;

    /// <summary>One bone at a time in seconds. A clip that doesn't repeat stays on its first or last frame outside its length.</summary>
    public Matrix Pose(string clip, double seconds, int bone, bool repeat)
    {
        var (frames, d) = _clips[clip];
        int last = frames - 1;
        double t = seconds * _fps;
        t = repeat ? (t % last + last) % last : Math.Clamp(t, 0, last);
        int f = Math.Min((int)t, last - 1), i = (f * Bones + bone) * Numbers, j = i + Bones * Numbers;
        float k = (float)(t - f);
        float V(int n) => d[i + n] + (d[j + n] - d[i + n]) * k;
        // The file has columns to multiply a point by; the game's matrices have rows.
        return new Matrix(V(0), V(4), V(8), 0, V(1), V(5), V(9), 0, V(2), V(6), V(10), 0, V(3), V(7), V(11), 1);
    }
}
