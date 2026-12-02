using System;
using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestPRL : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestIsPreReadyLaunch()
    {
        WithEnv("PRE_READY_LAUNCH", "true", () => Assert.IsTrue(BrainCloudS2SPrl.IsPreReadyLaunch()));
        WithEnv("PRE_READY_LAUNCH", null, () => Assert.IsFalse(BrainCloudS2SPrl.IsPreReadyLaunch()));
        yield break;
    }

    [UnityTest]
    public IEnumerator TestGetTimeoutSecs()
    {
        WithEnv("PRL_TIMEOUT_SECS", "42", () => Assert.AreEqual(42, BrainCloudS2SPrl.GetTimeoutSecs()));
        WithEnv("PRL_TIMEOUT_SECS", null, () =>
            WithEnv("PRE_READY_LAUNCH_TIMEOUT_SECS", null, () => Assert.AreEqual(60, BrainCloudS2SPrl.GetTimeoutSecs())));
        yield break;
    }

    [UnityTest]
    public IEnumerator TestParseServerContext()
    {
        WithEnv("SERVER_CONTEXT", "{\"lobbyId\":\"abc\"}", () => Assert.AreEqual("abc", BrainCloudS2SPrl.ParseServerContext()["lobbyId"]));
        WithEnv("SERVER_CONTEXT", "not json", () => Assert.AreEqual(0, BrainCloudS2SPrl.ParseServerContext().Count));
        yield break;
    }

    static void WithEnv(string name, string value, Action body)
    {
        string old = Environment.GetEnvironmentVariable(name);
        Environment.SetEnvironmentVariable(name, value);
        try { body(); }
        finally { Environment.SetEnvironmentVariable(name, old); }
    }
}
