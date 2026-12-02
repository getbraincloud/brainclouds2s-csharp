using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestBadRequests : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestSingleBadRequest()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(Call(ctx, BAD_OPERATION));
        Assert.AreNotEqual(200, Status(Last), Last);
    }

    [UnityTest]
    public IEnumerator TestQueueWithOneBad()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        yield return _tc.StartCoroutine(CallAll(ctx, TIME_READ, BAD_OPERATION, TIME_READ, TIME_READ));
        Assert.AreEqual(200, Status(Results[0]), Results[0]);
        Assert.AreNotEqual(200, Status(Results[1]), Results[1]);
        Assert.AreEqual(200, Status(Results[2]), Results[2]);
        Assert.AreEqual(200, Status(Results[3]), Results[3]);

        // several bad ones mixed in only fail themselves
        yield return _tc.StartCoroutine(CallAll(ctx, BAD_OPERATION, TIME_READ, BAD_OPERATION, BAD_OPERATION, TIME_READ, BAD_OPERATION, TIME_READ));
        for (int i = 0; i < Results.Length; i++)
        {
            if (i == 1 || i == 4 || i == 6) Assert.AreEqual(200, Status(Results[i]), Results[i]);
            else Assert.AreNotEqual(200, Status(Results[i]), Results[i]);
        }
    }
}
