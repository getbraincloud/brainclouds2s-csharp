using System;
using System.Collections;
using System.Collections.Generic;
using BrainCloud.JsonFx.Json;
using NUnit.Framework;
using Tests.PlayMode;
using UnityEngine.TestTools;

public class TestSessionExpiry : TestFixtureBase
{
    [UnityTest]
    public IEnumerator TestPacketLevelRecovers()
    {
        var ctx = _tc.context;
        yield return _tc.StartCoroutine(Auth(ctx));
        Assert.AreEqual(200, Status(Last), Last);
        string oldSession = ctx.SessionId;
        // the server answers an unknown session with HTTP 403 + packet-level 40365
        typeof(BrainCloudS2S).GetProperty("SessionId").SetValue(ctx, "invalid-session-id");
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(200, Status(Last), Last);
        Assert.IsNotNull(ctx.SessionId);
        Assert.AreNotEqual("invalid-session-id", ctx.SessionId);
        Assert.AreNotEqual(oldSession, ctx.SessionId);
    }

    [UnityTest]
    public IEnumerator TestMessageLevelRecovers()
    {
        var canned = new Canned(1);
        var ctx = canned.Attach(_tc.context);
        yield return _tc.StartCoroutine(Auth(ctx));
        int calls = 0;
        string response = null;
        ctx.Request(TIME_READ, r => { calls++; response = r; });
        yield return _tc.StartCoroutine(Pump(ctx, () => response != null));
        yield return _tc.StartCoroutine(Pump(ctx, () => false, 0.2f)); // a second callback would show up here
        Assert.AreEqual(200, Status(response), response);
        Assert.AreEqual(1, calls);
        Assert.AreEqual(2, canned.Auths, "expected 1 re-auth");
        CollectionAssert.AreEqual(new[] { "s1", "s2" }, canned.Sent, "request not resent on the new session");
    }

    [UnityTest]
    public IEnumerator TestRetryLimit()
    {
        var canned = new Canned(int.MaxValue);
        var ctx = canned.Attach(_tc.context);
        yield return _tc.StartCoroutine(Auth(ctx));
        string first = null, next = null;
        ctx.Request(TIME_READ, r => { first = r; canned.ExpiriesLeft = 0; });
        ctx.Request(TIME_READ, r => next = r);
        yield return _tc.StartCoroutine(Pump(ctx, () => next != null));
        Assert.AreEqual(SESSION_EXPIRED, Reason(first), first);
        Assert.AreEqual(4, canned.Auths, "expected 3 re-auths");
        Assert.AreEqual(200, Status(next), next);
    }

    [UnityTest]
    public IEnumerator TestReauthFailureFailsQueue()
    {
        var canned = new Canned(1);
        var ctx = canned.Attach(_tc.context);
        yield return _tc.StartCoroutine(Auth(ctx));
        canned.FailAuth = true;
        var responses = new List<string>();
        for (int i = 0; i < 3; i++) ctx.Request(TIME_READ, r => responses.Add(r));
        yield return _tc.StartCoroutine(Pump(ctx, () => responses.Count == 3));
        Assert.AreEqual(3, responses.Count, "not every request called back");
        foreach (var r in responses) Assert.AreEqual(Canned.AUTH_FAIL_REASON, Reason(r), r);
    }

    [UnityTest]
    public IEnumerator TestOtherErrorsNotRetried()
    {
        var canned = new Canned(0);
        var ctx = canned.Attach(_tc.context);
        yield return _tc.StartCoroutine(Auth(ctx));
        canned.NextError = 500;
        yield return _tc.StartCoroutine(Call(ctx, TIME_READ));
        Assert.AreEqual(500, Status(Last), Last);
        Assert.AreEqual(1, canned.Auths, "re-authenticated on a 500");
        Assert.AreEqual(1, canned.Sent.Count, "request resent");
    }

    // Fakes the server through TransportHook: auth hands out s1, s2, ...; requests expire while ExpiriesLeft > 0.
    class Canned
    {
        public const int AUTH_FAIL_REASON = 40213;
        public int Auths;
        public int ExpiriesLeft;
        public bool FailAuth;
        public int NextError; // one-shot non-expiry error status
        public List<string> Sent = new List<string>(); // session id of each non-auth packet

        public Canned(int expiriesLeft) { ExpiriesLeft = expiriesLeft; }

        public BrainCloudS2S Attach(BrainCloudS2S ctx)
        {
            ctx.TransportHook = Respond;
            return ctx;
        }

        string Respond(string packetJson)
        {
            var packet = (Dictionary<string, object>)JsonReader.Deserialize(packetJson);
            var message = (Dictionary<string, object>)((Array)packet["messages"]).GetValue(0);
            if ((string)message["operation"] == "AUTHENTICATE")
            {
                Auths++;
                if (FailAuth) return Packet(new { status = 403, reason_code = AUTH_FAIL_REASON, status_message = "canned auth failure" });
                return Packet(new { status = 200, data = new { sessionId = "s" + Auths, heartbeatSeconds = 1800 } });
            }
            Sent.Add(packet.ContainsKey("sessionId") ? (string)packet["sessionId"] : "");
            if (NextError != 0)
            {
                int status = NextError;
                NextError = 0;
                return Packet(new { status, reason_code = 0, status_message = "canned error" });
            }
            if (ExpiriesLeft > 0)
            {
                ExpiriesLeft--;
                return Packet(new { status = 403, reason_code = SESSION_EXPIRED, status_message = "canned expiry" });
            }
            return Packet(new { status = 200, data = new { server_time = 1 } });
        }

        // HTTP 200 with the result as messageResponses[0], the message-level shape
        static string Packet(object message) => JsonWriter.Serialize(new { packetId = 0, messageResponses = new[] { message } });
    }
}
