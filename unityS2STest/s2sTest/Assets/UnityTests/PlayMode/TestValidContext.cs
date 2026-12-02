using System;
using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestValidContext : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestAuthenticate()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        Assert.AreEqual(200, Status(Last), Last);
        Assert.IsNotNull(ctx.SessionId);

        // two auths back to back both succeed
        ctx = NewContext();
        int ok = 0, done = 0;
        for (int i = 0; i < 2; i++) ctx.Authenticate(r => { done++; if (Status(r) == 200) ok++; });
        yield return _tc.StartCoroutine(Pump(ctx, () => done == 2));
        Assert.AreEqual(2, ok);

        // a request queued right after authenticate() waits for it
        ctx = NewContext();
        string auth = null, time = null;
        ctx.Authenticate(r => auth = r);
        ctx.Request(TIME_READ, r => time = r);
        yield return _tc.StartCoroutine(Pump(ctx, () => auth != null && time != null));
        Assert.AreEqual(200, Status(auth), auth);
        Assert.AreEqual(200, Status(time), time);
    }

    [UnityTest]
    public IEnumerator TestRunScript()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Call(ctx, RUN_SCRIPT));
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestSuccessiveCalls()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(CallAll(ctx, TIME_READ, TIME_READ, TIME_READ));
        long last = 0;
        foreach (var r in Results)
        {
            Assert.AreEqual(200, Status(r), r);
            long t = Convert.ToInt64(Data(r)["server_time"]);
            Assert.GreaterOrEqual(t, last, "responses out of order");
            last = t;
        }
    }

    [UnityTest]
    public IEnumerator TestBadRequestJson()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Call(ctx, "{}"));
        Assert.IsNotNull(Parse(Last), "no JSON callback for an empty request");
        Assert.AreNotEqual(200, Status(Last));
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestBadRequest()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Call(ctx, BAD_OPERATION));
        Assert.AreNotEqual(200, Status(Last), Last);
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestRunScriptUnicode()
    {
        // testScript2 doesn't echo, so check the packet going out carries the text intact
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        string sent = null;
        ctx.TransportHook = p => { sent = p; return null; };
        yield return _tc.StartCoroutine(Call(ctx, UNICODE_SCRIPT));
        ctx.TransportHook = null;
        Assert.AreEqual(200, Status(Last), Last);
        Assert.IsTrue(sent != null && sent.Contains(UNICODE_TEXT), "unicode text not sent unchanged");
    }

    [UnityTest]
    public IEnumerator TestRequestBeforeAuthFails()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.IsNotNull(Parse(Last), "no JSON callback");
        Assert.AreNotEqual(200, Status(Last));
        Assert.IsNull(ctx.SessionId, "request authenticated the context");
    }
}
