using System.Runtime.InteropServices;
using UnityEngine;

public static class OpenCVInterop
{
    [DllImport("opencvAgainn", CallingConvention = CallingConvention.Cdecl)]
    public static extern double GetImageAverageBrightness(string imagePath);
}
