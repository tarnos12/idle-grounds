using System;
using System.Collections;
using IdleGrounds.Game;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace IdleGrounds.PlayMode.Tests
{
    /// <summary>The <c>-mute</c> player option: silent whatever the Sound setting says (owner rule for test runs of a build).</summary>
    public class LaunchOptionsTests
    {
        bool hadPref; int pref;
        GameObject keeper, service;

        [SetUp]
        public void SetUp() { hadPref = PlayerPrefs.HasKey(AudioService.MutePref); pref = PlayerPrefs.GetInt(AudioService.MutePref, 0); }

        [TearDown]
        public void TearDown()
        {
            if (keeper != null) Object.DestroyImmediate(keeper);
            if (service != null) Object.DestroyImmediate(service);
            if (hadPref) PlayerPrefs.SetInt(AudioService.MutePref, pref); else PlayerPrefs.DeleteKey(AudioService.MutePref);
            LaunchOptions.Apply(Environment.GetCommandLineArgs());
            AudioListener.volume = 0f;      // test runs stay silent
        }

        [Test]
        public void Mute_Flag_Is_Read_From_The_Command_Line()
        {
            Assert.IsTrue(LaunchOptions.Has(new[] { "IdleGrounds.exe", "-logFile", "x.log", "-MUTE" }, LaunchOptions.MuteFlag));
            Assert.IsFalse(LaunchOptions.Has(new[] { "IdleGrounds.exe", "-logFile", "x.log" }, LaunchOptions.MuteFlag));
            Assert.IsFalse(LaunchOptions.Has(new[] { "-mute" }, LaunchOptions.MuteFlag), "args[0] is the exe path");
            Assert.IsFalse(LaunchOptions.Has(null, LaunchOptions.MuteFlag));
        }

        [UnityTest]
        public IEnumerator Muted_Run_Stays_Silent_When_The_Settings_Turn_Sound_On()
        {
            LaunchOptions.Apply(new[] { "IdleGrounds.exe", "-mute" });
            Assert.AreEqual(0f, AudioListener.volume);
            keeper = LaunchOptions.StartKeeper();
            service = new GameObject("AudioService (test)");
            var a = service.AddComponent<AudioService>();
            var lib = ScriptableObject.CreateInstance<SfxLibrary>();
            lib.entries.Add(new SfxLibrary.Entry { name = "click", clip = AudioClip.Create("click", 441, 1, 44100, false), volume = 1f });
            typeof(AudioService).GetField("library", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance).SetValue(a, lib);

            a.SetMuted(false);                       // the Sound setting (or a pref) turned on ...
            AudioListener.volume = 1f;               // ... and something raises the master volume
            yield return null;
            yield return null;
            Assert.AreEqual(0f, AudioListener.volume, "the keeper puts the volume back to 0");
            a.PlayInternal("click");
            Assert.AreEqual(0, a.PlayCount, "no clip starts");
            foreach (var src in service.GetComponents<AudioSource>()) Assert.IsFalse(src.isPlaying);

            // the same call does start the clip without the option (listener still at 0): the guard is what stops it
            LaunchOptions.Apply(new[] { "IdleGrounds.exe" });
            a.PlayInternal("click");
            Assert.AreEqual(1, a.PlayCount);
            Object.Destroy(lib);
        }
    }
}
