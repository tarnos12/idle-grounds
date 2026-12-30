using System;
using UnityEngine;

namespace IdleGrounds.Game
{
    /// <summary>
    /// Command-line options of a built player (read once, before the first scene loads):
    /// <list type="bullet">
    /// <item><c>-mute</c>: the run is silent whatever the Sound setting or a loaded save says. <see cref="AudioService"/>
    ///   starts no clip at all, and a keeper object holds <c>AudioListener.volume</c> at 0 (test runs of a build).</item>
    /// </list>
    /// The save folder of such a run is redirected with the environment variable IDLEGROUNDS_SAVE_DIR
    /// (<see cref="SaveService.SaveDir"/>).
    /// </summary>
    public static class LaunchOptions
    {
        public const string MuteFlag = "-mute";

        /// <summary>True = this run was started with <c>-mute</c>. No setting or save can clear it.</summary>
        public static bool Mute { get; private set; }

        public static bool Has(string[] args, string flag)
        {
            if (args == null) return false;
            for (int i = 1; i < args.Length; i++)                   // args[0] is the exe
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSplashScreen)]
        static void ReadCommandLine()
        {
            try { Apply(Environment.GetCommandLineArgs()); } catch { Mute = false; }
        }

        /// <summary>Take the options from <paramref name="args"/> (the player's command line; tests pass their own).</summary>
        public static void Apply(string[] args)
        {
            Mute = Has(args, MuteFlag);
            if (Mute) AudioListener.volume = 0f;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void BeforeFirstScene()
        {
            if (!Mute) return;
            StartKeeper();
            Debug.Log("[Launch] -mute: AudioListener.volume = " + AudioListener.volume + ", save folder: " + SaveService.SaveDir);
        }

        public static GameObject StartKeeper()
        {
            AudioListener.volume = 0f;
            var go = new GameObject("MuteKeeper") { hideFlags = HideFlags.HideInHierarchy };
            if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<MuteKeeper>();
            return go;
        }
    }

    /// <summary>Only exists in a <c>-mute</c> run: puts the listener volume back to 0 if anything raised it.</summary>
    [DefaultExecutionOrder(32000)]
    public sealed class MuteKeeper : MonoBehaviour
    {
        void Awake() => Hold();
        void Update() => Hold();
        void LateUpdate() => Hold();
        static void Hold() { if (AudioListener.volume != 0f) AudioListener.volume = 0f; }
    }
}
