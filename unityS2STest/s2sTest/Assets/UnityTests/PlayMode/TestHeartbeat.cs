using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestHeartbeat : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestKeepsSessionAlive()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        string session = ctx.SessionId;
        yield return _tc.StartCoroutine(Send(ctx, cb => ctx.SendHeartbeat(cb)));
        Assert.AreEqual(200, Status(Last), Last);
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
        Assert.AreEqual(session, ctx.SessionId);
    }
}
