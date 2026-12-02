using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestBadServerSecret : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestAuthFails()
    {
        var ctx = NewContext(serverSecret: "not-the-secret");
        yield return _tc.StartCoroutine(Auth(ctx));
        Assert.IsNotNull(Parse(Last), "no JSON callback");
        Assert.AreNotEqual(200, Status(Last));
        Assert.IsNull(ctx.SessionId);
    }

    [UnityTest]
    public IEnumerator TestSuccessiveCallsFail()
    {
        var ctx = NewContext(serverSecret: "not-the-secret");
        var responses = new List<string>();
        ctx.Authenticate(r => responses.Add(r));
        for (int i = 0; i < 3; i++) ctx.Request(TIME_READ, r => responses.Add(r));
        yield return _tc.StartCoroutine(Pump(ctx, () => responses.Count == 4));
        Assert.AreEqual(4, responses.Count, "not every request called back");
        foreach (var r in responses) Assert.AreNotEqual(200, Status(r), r);
        // and again once the context knows the auth failed
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.IsNotNull(Last, "no callback after failed auth");
        Assert.AreNotEqual(200, Status(Last));
    }
}
