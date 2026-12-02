using System.Collections;
using System.Text;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine;
using UnityEngine.TestTools;

public class TestLogging : TestFixtureBase
{
    StringBuilder _log = new StringBuilder();

    void Capture(string message, string stackTrace, LogType type) => _log.AppendLine(message);

    [UnityTest]
    public IEnumerator TestSecretRedaction()
    {
        Application.logMessageReceived += Capture;
        try
        {
            var ctx = _tc.context;
            yield return _tc.StartCoroutine(Auth(ctx));
            yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
            string log = _log.ToString();
            Assert.IsFalse(log.Contains(ServerSecret), "server secret logged");
            Assert.IsFalse(log.Contains(ctx.SessionId), "session id logged");
            Assert.IsTrue(log.Contains("[REDACTED]"), "nothing redacted");

            _log.Clear();
            ctx = NewContext();
            ctx.ShowSecretLogs(true);
            yield return _tc.StartCoroutine(Auth(ctx));
            Assert.IsTrue(_log.ToString().Contains(ctx.SessionId), "session id hidden with ShowSecretLogs(true)");
        }
        finally
        {
            Application.logMessageReceived -= Capture;
        }
    }
}
