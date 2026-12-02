using System.Collections;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestCreateContext : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestCreate()
    {
        var ctx = NewContext();
        Assert.IsTrue(ctx.IsInitialized);
        Assert.IsNull(ctx.SessionId, "new context already has a session");
        yield break;
    }
}
