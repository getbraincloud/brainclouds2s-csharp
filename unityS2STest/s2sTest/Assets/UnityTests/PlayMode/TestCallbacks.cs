using System.Collections;
using System.IO;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

// RunWithTimeout is N/A: C# has no RunCallbacks(timeout).
public class TestCallbacks : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestNullCallback()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        ctx.Request(TIME_READ, null);
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ)); // queued behind it, so the null one completed first
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestErrorReturnsJson()
    {
        // empty body, HTTP error with no messages, transport failure
        foreach (var body in new[] { "", "{\"status\":500,\"reason_code\":0}", null })
        {
            var ctx = new BrainCloudS2S();
            ctx.Init("00000", "canned", "canned", false, "http://localhost:1/s2sdispatcher");
            ctx.TransportHook = p => body ?? throw new IOException("canned network failure");
            yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
            Assert.IsNotNull(Parse(Last), "no JSON for body " + (body ?? "<throw>"));
            Assert.AreNotEqual(200, Status(Last));
            Assert.AreNotEqual(0, Status(Last), "no status");
        }
        // real connection failure
        var offline = new BrainCloudS2S();
        offline.Init("00000", "canned", "canned", false, "http://localhost:1/s2sdispatcher");
        yield return _tc.StartCoroutine(Call(offline, TIME_READ));
        Assert.AreEqual(900, Status(Last), Last);
    }
}
