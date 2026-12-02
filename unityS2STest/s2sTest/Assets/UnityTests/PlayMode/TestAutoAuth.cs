using System;
using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestAutoAuth : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestFirstRequestAuthenticates()
    {
        var ctx = NewContext(autoAuth: true);
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
        Assert.IsNotNull(ctx.SessionId);
    }

    [UnityTest]
    public IEnumerator TestRunScript()
    {
        var ctx = NewContext(autoAuth: true);
        yield return _tc.StartCoroutine(Call(ctx, RUN_SCRIPT));
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestSuccessiveCalls()
    {
        var ctx = NewContext(autoAuth: true);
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
    public IEnumerator TestBadRequest()
    {
        var ctx = NewContext(autoAuth: true);
        yield return _tc.StartCoroutine(Call(ctx, BAD_OPERATION));
        Assert.AreNotEqual(200, Status(Last), Last);
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestBadSecretFails()
    {
        var ctx = NewContext(autoAuth: true, serverSecret: "not-the-secret");
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.IsNotNull(Parse(Last), "no JSON callback");
        Assert.AreNotEqual(200, Status(Last));
        Assert.IsNull(ctx.SessionId);
    }
}
