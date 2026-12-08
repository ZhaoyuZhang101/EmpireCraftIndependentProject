using System;
using System.IO;
using System.Reflection;
using System.Diagnostics;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Rendering;
using Orbis.Flat;

// In an unpaused D3D11 Play session, run CityMapUploadProbe.Run and poll its output report.
public static class CityMapUploadProbe
{
    public static string Run(string output)
    {
        if (!Application.isPlaying || SystemInfo.graphicsDeviceType != GraphicsDeviceType.Direct3D11)
            throw new InvalidOperationException("City map upload validation requires D3D11 Play mode");
        File.WriteAllText(output, "RUNNING");
        _ = Record(output);
        return output;
    }

    static async Task Record(string output)
    {
        try { await Measure(output, true); }
        catch (Exception error) { File.WriteAllText(output, "FAIL " + error); }
    }

    public static async Task<string> Measure(string output, bool perFrame)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(FlatWorldApp).Assembly.GetType("Orbis.Flat.CityMapTextureUpload", true);
        var report = new System.Text.StringBuilder();
        foreach (int size in new[] { 2048, 4096 })
        {
            var rgba = new byte[size * size * 4];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int i = 4 * (y * size + x);
                byte a = (byte)((x ^ (y * 9)) & 255);
                rgba[i] = (byte)((x & 255) * a / 255);
                rgba[i+1] = (byte)((y & 255) * a / 255);
                rgba[i+2] = (byte)(((x >> 3 ^ y) & 255) * a / 255);
                rgba[i+3] = a;
            }
            Texture2D reference = null;
            IDisposable upload = null;
            RenderTexture result = null;
            try
            {
                var timer = Stopwatch.StartNew();
                upload = (IDisposable)Activator.CreateInstance(type, flags, null, new object[] { size, "City upload validation" }, null);
                double setup = timer.Elapsed.TotalMilliseconds;
                var advance = (Func<byte[],bool>)type.GetMethod("Advance", flags).CreateDelegate(typeof(Func<byte[],bool>), upload);
                var take = (Func<RenderTexture>)type.GetMethod("Take", flags).CreateDelegate(typeof(Func<RenderTexture>), upload);
                int steps = 0, worstStep = 0;
                double worst = 0;
                bool ready;
                do
                {
                    if (perFrame) await Awaitable.NextFrameAsync();
                    timer.Restart();
                    ready = advance(rgba);
                    double elapsed = timer.Elapsed.TotalMilliseconds;
                    if (elapsed > worst) { worst = elapsed; worstStep = steps + 1; }
                    if (steps == 0 && !ready)
                    {
                        try { take(); throw new Exception("Published an incomplete texture"); }
                        catch (InvalidOperationException) { }
                    }
                    if (++steps > size || (steps == 1 && ready)) throw new InvalidOperationException("Invalid upload progression");
                } while (!ready);
                result = take();
                // Issue the synchronous reference upload after the timed stream. Creating a texture immediately
                // after Apply on a 64 MiB reference otherwise measures the previous transfer's GPU wait.
                reference = new Texture2D(size, size, TextureFormat.RGBA32, true, false);
                reference.SetPixelData(rgba, 0); reference.Apply(true, false);
                if (!result.IsCreated() || result.mipmapCount != reference.mipmapCount || result.graphicsFormat != reference.graphicsFormat)
                    throw new InvalidOperationException("Incorrect texture storage or mip chain");
                int maxDifference = 0;
                long mismatches = 0, compared = 0;
                for (int mip = 0; mip < reference.mipmapCount; mip++)
                {
                    var a = AsyncGPUReadback.Request(reference, mip, TextureFormat.RGBA32);
                    var b = AsyncGPUReadback.Request(result, mip, TextureFormat.RGBA32);
                    a.WaitForCompletion(); b.WaitForCompletion();
                    if (a.hasError || b.hasError) throw new InvalidOperationException("GPU readback failed");
                    var original = a.GetData<byte>(); var actual = b.GetData<byte>();
                    if (original.Length != actual.Length) throw new InvalidOperationException("Mip dimensions");
                    for (int i = 0; i < original.Length; i++)
                    {
                        int difference = Math.Abs(original[i] - actual[i]);
                        if (mip == 0 && difference != 0) throw new InvalidOperationException($"Base pixel differs at byte {i}");
                        if (difference > 0) mismatches++;
                        maxDifference = Math.Max(maxDifference, difference);
                    }
                    compared += original.Length;
                }
                report.AppendLine($"{size}: {steps} strips, setup {setup:F2} ms, worst submission {worst:F2} ms on strip {worstStep}, {reference.mipmapCount} levels, {compared} channels, {mismatches} rounded channels, max difference {maxDifference}/255");
                if (maxDifference > 5) throw new InvalidOperationException("Mips diverge from the original city art: " + report);
            }
            finally
            {
                upload?.Dispose();
                if (result) UnityEngine.Object.Destroy(result);
                if (reference) UnityEngine.Object.Destroy(reference);
            }
        }
        report.AppendLine("PASS");
        File.WriteAllText(output, report.ToString());
        return report.ToString();
    }
}
