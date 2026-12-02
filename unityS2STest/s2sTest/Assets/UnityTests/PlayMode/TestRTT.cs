using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestRTT : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestEnableAndReceive()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Send(ctx, cb => ctx.EnableRTT(cb)));
        Assert.IsTrue(ctx.IsRTTEnabled(), "RTT not connected: " + Last);

        string raw = null;
        ctx.RegisterRTTRawCallback(r => raw = r);
        yield return _tc.StartCoroutine(Send(ctx, cb => ctx.ConnectToChannel(AppId + ":sy:mysyschannel", cb)));
        Assert.AreEqual(200, Status(Last), Last);

        ctx.SendRawRTTPacket(new Dictionary<string, object> { { "playerName", "braincloudTester" } });
        yield return _tc.StartCoroutine(Pump(ctx, () => raw != null));
        Assert.IsNotNull(raw, "no raw RTT message received");
    }

    [UnityTest]
    public IEnumerator TestDisable()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Send(ctx, cb => ctx.EnableRTT(cb)));
        Assert.IsTrue(ctx.IsRTTEnabled(), "RTT not connected: " + Last);
        ctx.DisableRTT();
        yield return _tc.StartCoroutine(Pump(ctx, () => !ctx.IsRTTEnabled()));
        Assert.IsFalse(ctx.IsRTTEnabled(), "still enabled after DisableRTT");
        yield return _tc.StartCoroutine(Send(ctx, cb => ctx.EnableRTT(cb)));
        Assert.IsTrue(ctx.IsRTTEnabled(), "re-enable failed: " + Last);
    }
}
