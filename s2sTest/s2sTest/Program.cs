// S2S test catalogue (scripts/s2slibs/README.md): each case runs as startTest("<Group>.<Case>").
// Output is parsed by bccm: "-----<Name> START-----", "----- PASS -----", "TESTS FAIL - <Name> - <message>".

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using BrainCloud.JsonFx.Json;

namespace s2sTest
{
    class Program
    {
        const string TIME_READ = "{\"service\":\"time\",\"operation\":\"READ\"}";
        const string BAD_OPERATION = "{\"service\":\"time\",\"operation\":\"REAAAD\"}";
        const string RUN_SCRIPT = "{\"service\":\"script\",\"operation\":\"RUN\",\"data\":{\"scriptName\":\"AddTwoNumbers\",\"scriptData\":{\"num1\":1,\"num2\":2}}}";
        const string UNICODE_TEXT = "Player wysłał(a) ci zaproszenie do znajomych 日本語";
        const string UNICODE_SCRIPT = "{\"service\":\"script\",\"operation\":\"RUN\",\"data\":{\"scriptName\":\"testScript2\",\"scriptData\":{\"profileIds\":[\"Some profile ID\"],\"alertContent\":{\"body\":\"" + UNICODE_TEXT + "\"},\"customData\":{}}}}";
        const int SESSION_EXPIRED = 40365;

        static string s2sUrl = "";
        static string appId = "";
        static string serverName = "";
        static string serverSecret = "";

        static string currentTestName = "";
        static int failures = 0;

        static void Main(string[] args)
        {
            LoadIds();

            // CreateContext
            Test("CreateContext.Create", () =>
            {
                var ctx = NewContext();
                Expect(ctx.IsInitialized, "context not initialized");
                Expect(ctx.SessionId == null, "new context already has a session");
            });

            // ValidContext
            var valid = NewContext();
            Test("ValidContext.Authenticate", () =>
            {
                ExpectOk(Auth(valid));
                Expect(valid.SessionId != null, "no session after auth");

                // two auths back to back both succeed
                var ctx = NewContext();
                int ok = 0, done = 0;
                for (int i = 0; i < 2; i++) ctx.Authenticate(r => { done++; if (Status(Parse(r)) == 200) ok++; });
                Pump(ctx, () => done == 2);
                Expect(ok == 2, ok + "/2 auths succeeded");

                // a request queued right after authenticate() waits for it
                ctx = NewContext();
                string auth = null, time = null;
                ctx.Authenticate(r => auth = r);
                ctx.Request(TIME_READ, r => time = r);
                Pump(ctx, () => auth != null && time != null);
                ExpectOk(Parse(auth));
                ExpectOk(Parse(time));
            });
            Test("ValidContext.RunScript", () => ExpectOk(Call(valid, RUN_SCRIPT)));
            Test("ValidContext.SuccessiveCalls", () => ExpectInOrder(valid, TIME_READ, TIME_READ, TIME_READ));
            Test("ValidContext.BadRequestJson", () =>
            {
                ExpectFail(Call(valid, "{}"));
                ExpectOk(Call(valid, TIME_READ));
            });
            Test("ValidContext.BadRequest", () =>
            {
                ExpectFail(Call(valid, BAD_OPERATION));
                ExpectOk(Call(valid, TIME_READ));
            });
            Test("ValidContext.RunScriptUnicode", () =>
            {
                // testScript2 doesn't echo, so check the packet going out carries the text intact
                string sent = null;
                valid.TransportHook = p => { sent = p; return null; };
                var r = Call(valid, UNICODE_SCRIPT);
                valid.TransportHook = null;
                ExpectOk(r);
                Expect(sent != null && sent.Contains(UNICODE_TEXT), "unicode text not sent unchanged");
            });
            Test("ValidContext.RequestBeforeAuthFails", () =>
            {
                var ctx = NewContext();
                ExpectFail(Call(ctx, TIME_READ));
                Expect(ctx.SessionId == null, "request authenticated the context");
            });

            // AutoAuth
            var auto = NewContext(autoAuth: true);
            Test("AutoAuth.FirstRequestAuthenticates", () =>
            {
                ExpectOk(Call(auto, TIME_READ));
                Expect(auto.SessionId != null, "no session after first auto-auth request");
            });
            Test("AutoAuth.RunScript", () => ExpectOk(Call(auto, RUN_SCRIPT)));
            Test("AutoAuth.SuccessiveCalls", () => ExpectInOrder(auto, TIME_READ, TIME_READ, TIME_READ));
            Test("AutoAuth.BadRequest", () =>
            {
                ExpectFail(Call(auto, BAD_OPERATION));
                ExpectOk(Call(auto, TIME_READ));
            });
            Test("AutoAuth.BadSecretFails", () =>
            {
                var bad = NewContext(autoAuth: true, secret: "not-the-secret");
                var r = Call(bad, TIME_READ);
                ExpectFail(r);
                Expect(bad.SessionId == null, "session set after failed auth");
            });

            // BadServerSecret
            Test("BadServerSecret.AuthFails", () =>
            {
                var bad = NewContext(secret: "not-the-secret");
                ExpectFail(Auth(bad));
                Expect(bad.SessionId == null, "session set after failed auth");
            });
            Test("BadServerSecret.SuccessiveCallsFail", () =>
            {
                var bad = NewContext(secret: "not-the-secret");
                var responses = new List<string>();
                bad.Authenticate(r => responses.Add(r));
                for (int i = 0; i < 3; i++) bad.Request(TIME_READ, r => responses.Add(r));
                Pump(bad, () => responses.Count == 4);
                foreach (var r in responses) ExpectFail(Parse(r));
                // and again once the context knows the auth failed
                ExpectFail(Call(bad, TIME_READ));
            });

            // BadRequests
            var badReq = NewContext();
            Test("BadRequests.SingleBadRequest", () =>
            {
                ExpectOk(Auth(badReq));
                ExpectFail(Call(badReq, BAD_OPERATION));
            });
            Test("BadRequests.QueueWithOneBad", () =>
            {
                var results = CallAll(badReq, TIME_READ, BAD_OPERATION, TIME_READ, TIME_READ);
                ExpectOk(results[0]);
                ExpectFail(results[1]);
                ExpectOk(results[2]);
                ExpectOk(results[3]);

                // several bad ones mixed in only fail themselves
                results = CallAll(badReq, BAD_OPERATION, TIME_READ, BAD_OPERATION, BAD_OPERATION, TIME_READ, BAD_OPERATION, TIME_READ);
                for (int i = 0; i < results.Count; i++)
                {
                    if (i == 1 || i == 4 || i == 6) ExpectOk(results[i]);
                    else ExpectFail(results[i]);
                }
            });

            // SessionExpiry
            Test("SessionExpiry.PacketLevelRecovers", () =>
            {
                var ctx = NewContext();
                ExpectOk(Auth(ctx));
                string oldSession = ctx.SessionId;
                // the server answers an unknown session with HTTP 403 + packet-level 40365
                typeof(BrainCloudS2S).GetProperty("SessionId").SetValue(ctx, "invalid-session-id");
                ExpectOk(Call(ctx, TIME_READ));
                Expect(ctx.SessionId != null && ctx.SessionId != "invalid-session-id" && ctx.SessionId != oldSession, "no new session");
            });
            Test("SessionExpiry.MessageLevelRecovers", () =>
            {
                var canned = new Canned(expiriesLeft: 1);
                var ctx = canned.Context();
                ExpectOk(Auth(ctx));
                int calls = 0;
                string response = null;
                ctx.Request(TIME_READ, r => { calls++; response = r; });
                Pump(ctx, () => response != null);
                Pump(ctx, () => false, 200); // a second callback would show up here
                ExpectOk(Parse(response));
                Expect(calls == 1, "callback ran " + calls + " times");
                Expect(canned.Auths == 2, "expected 1 re-auth, got " + (canned.Auths - 1));
                Expect(canned.Sent.Count == 2 && canned.Sent[1] == "s2", "request not resent on the new session: " + string.Join(",", canned.Sent));
            });
            Test("SessionExpiry.RetryLimit", () =>
            {
                var canned = new Canned(expiriesLeft: int.MaxValue);
                var ctx = canned.Context();
                ExpectOk(Auth(ctx));
                string first = null, next = null;
                ctx.Request(TIME_READ, r => { first = r; canned.ExpiriesLeft = 0; });
                ctx.Request(TIME_READ, r => next = r);
                Pump(ctx, () => next != null);
                var firstResult = Parse(first);
                Expect(Reason(firstResult) == SESSION_EXPIRED, "expected 40365, got " + first);
                Expect(canned.Auths == 4, "expected 3 re-auths, got " + (canned.Auths - 1));
                ExpectOk(Parse(next));
            });
            Test("SessionExpiry.ReauthFailureFailsQueue", () =>
            {
                var canned = new Canned(expiriesLeft: 1);
                var ctx = canned.Context();
                ExpectOk(Auth(ctx));
                canned.FailAuth = true;
                var responses = new List<string>();
                for (int i = 0; i < 3; i++) ctx.Request(TIME_READ, r => responses.Add(r));
                Pump(ctx, () => responses.Count == 3);
                foreach (var r in responses) Expect(Reason(Parse(r)) == Canned.AUTH_FAIL_REASON, "expected the auth failure, got " + r);
            });

            Test("SessionExpiry.OtherErrorsNotRetried", () =>
            {
                var canned = new Canned(expiriesLeft: 0);
                var ctx = canned.Context();
                ExpectOk(Auth(ctx));
                canned.NextError = 500;
                var r = Call(ctx, TIME_READ);
                Expect(Status(r) == 500, "expected the 500, got " + JsonWriter.Serialize(r));
                Expect(canned.Auths == 1, "re-authenticated on a 500");
                Expect(canned.Sent.Count == 1, "request resent");
            });

            // Callbacks: RunWithTimeout and Sync.Request are N/A (no RunCallbacks(timeout) or blocking request in C#).
            Test("Callbacks.NullCallback", () =>
            {
                var ctx = NewContext();
                ExpectOk(Auth(ctx));
                ctx.Request(TIME_READ, null);
                ExpectOk(Call(ctx, TIME_READ)); // queued behind it, so the null one completed first
            });
            Test("Callbacks.ErrorReturnsJson", () =>
            {
                // empty body, HTTP error with no messages, transport failure
                foreach (var body in new[] { "", "{\"status\":500,\"reason_code\":0}", null })
                {
                    var ctx = new BrainCloudS2S();
                    ctx.Init("00000", "canned", "canned", false, "http://localhost:1/s2sdispatcher");
                    ctx.TransportHook = p => body ?? throw new IOException("canned network failure");
                    var r = Call(ctx, TIME_READ);
                    Expect(r.ContainsKey("status") && Status(r) != 200, "no error status for body " + (body ?? "<throw>"));
                }
                // real connection failure
                var offline = new BrainCloudS2S();
                offline.Init("00000", "canned", "canned", false, "http://localhost:1/s2sdispatcher");
                Expect(Status(Call(offline, TIME_READ)) == 900, "expected 900 for a refused connection");
            });

            // Heartbeat
            Test("Heartbeat.KeepsSessionAlive", () =>
            {
                var ctx = NewContext();
                ExpectOk(Auth(ctx));
                string session = ctx.SessionId;
                string hb = null;
                ctx.SendHeartbeat(r => hb = r);
                Pump(ctx, () => hb != null);
                ExpectOk(Parse(hb));
                ExpectOk(Call(ctx, TIME_READ));
                Expect(ctx.SessionId == session, "session changed");
            });

            // GlobalFileV3
            RunGlobalFileV3(valid);

            // PRL
            Test("PRL.IsPreReadyLaunch", () =>
            {
                WithEnv("PRE_READY_LAUNCH", "true", () => Expect(BrainCloudS2SPrl.IsPreReadyLaunch(), "true not detected"));
                WithEnv("PRE_READY_LAUNCH", null, () => Expect(!BrainCloudS2SPrl.IsPreReadyLaunch(), "unset reported as PRL"));
            });
            Test("PRL.GetTimeoutSecs", () =>
            {
                WithEnv("PRL_TIMEOUT_SECS", "42", () => Expect(BrainCloudS2SPrl.GetTimeoutSecs() == 42, "PRL_TIMEOUT_SECS ignored"));
                WithEnv("PRL_TIMEOUT_SECS", null, () =>
                    WithEnv("PRE_READY_LAUNCH_TIMEOUT_SECS", null, () => Expect(BrainCloudS2SPrl.GetTimeoutSecs() == 60, "default not 60")));
            });
            Test("PRL.ParseServerContext", () =>
            {
                WithEnv("SERVER_CONTEXT", "{\"lobbyId\":\"abc\"}", () =>
                    Expect((string)BrainCloudS2SPrl.ParseServerContext()["lobbyId"] == "abc", "lobbyId not parsed"));
                WithEnv("SERVER_CONTEXT", "not json", () => Expect(BrainCloudS2SPrl.ParseServerContext().Count == 0, "bad json not empty"));
            });

            // Logging
            Test("Logging.SecretRedaction", () =>
            {
                CaptureConsole(log =>
                {
                    var ctx = NewContext();
                    ExpectOk(Auth(ctx));
                    Call(ctx, TIME_READ);
                    Expect(!log.ToString().Contains(serverSecret) && !log.ToString().Contains(ctx.SessionId), "secret or session id logged");
                    Expect(log.ToString().Contains("[REDACTED]"), "nothing redacted");
                });
                CaptureConsole(log =>
                {
                    var ctx = NewContext();
                    ctx.ShowSecretLogs(true);
                    ExpectOk(Auth(ctx));
                    Expect(log.ToString().Contains(ctx.SessionId), "session id hidden with ShowSecretLogs(true)");
                }, echo: false);
            });

            // RTT last; it leaves a socket behind
            Test("RTT.EnableAndReceive", () =>
            {
                string connected = null, raw = null;
                valid.EnableRTT(r => connected = r);
                Pump(valid, () => connected != null);
                Expect(valid.IsRTTEnabled(), "RTT not connected: " + connected);
                valid.RegisterRTTRawCallback(r => raw = r);
                ExpectOk(Wait(valid, cb => valid.ConnectToChannel(appId + ":sy:mysyschannel", cb)));
                valid.SendRawRTTPacket(new Dictionary<string, object> { { "playerName", "braincloudTester" } });
                Pump(valid, () => raw != null);
            });
            Test("RTT.Disable", () =>
            {
                if (!valid.IsRTTEnabled())
                {
                    string c = null;
                    valid.EnableRTT(r => c = r);
                    Pump(valid, () => c != null);
                }
                valid.DisableRTT();
                Pump(valid, () => !valid.IsRTTEnabled());
                Expect(!valid.IsRTTEnabled(), "still enabled after DisableRTT");
                string connected = null;
                valid.EnableRTT(r => connected = r);
                Pump(valid, () => connected != null);
                Expect(valid.IsRTTEnabled(), "re-enable failed: " + connected);
                valid.DisableRTT();
            });

            if (failures == 0)
            {
                Console.WriteLine("\nALL TESTS PASS!");
                Environment.Exit(0);
            }
            Console.WriteLine("\n" + failures + " TEST(S) FAILED");
            Environment.Exit(1);
        }

        static void RunGlobalFileV3(BrainCloudS2S ctx)
        {
            var gfv3 = ctx.GlobalFileV3;
            string fileId = "", treeId = "";
            int fileVersion = 1;
            // Unique per run so parallel runs on the same app don't collide.
            string folder = "ut_" + Guid.NewGuid().ToString("N").Substring(0, 12);
            string renamed = folder + "_renamed";

            Test("GlobalFileV3.GetGlobalFileList", () =>
            {
                ExpectOk(Wait(ctx, cb => gfv3.SysGetGlobalFileList("", true, cb)));
                // the cases below work inside s2s_test_folder; create it if this app doesn't have it yet
                if (Status(Wait(ctx, cb => gfv3.SysLookupFolder("s2s_test_folder", cb))) != 200)
                    Wait(ctx, cb => gfv3.SysCreateFolder("", -1, "s2s_test_folder", "S2S integration test root", false, cb));
            });
            Test("GlobalFileV3.LookupFolder", () => ExpectOk(Wait(ctx, cb => gfv3.SysLookupFolder("s2s_test_folder", cb))));
            Test("GlobalFileV3.CreateFolder", () =>
            {
                var r = Wait(ctx, cb => gfv3.SysCreateFolder("s2s_test_folder", -1, folder, "S2S integration test folder", false, cb));
                ExpectOk(r);
                treeId = (string)Data(r)["createdTreeId"];
            });
            Test("GlobalFileV3.UploadGlobalFile", () =>
            {
                byte[] bytes = System.Text.Encoding.UTF8.GetBytes("Hello from brainCloud S2S file upload test!");
                var r = Wait(ctx, cb => gfv3.UploadGlobalFile(treeId, "s2s_test_file.txt", true, bytes, cb));
                ExpectOk(r);
                var details = (Dictionary<string, object>)((Dictionary<string, object>)Data(r)["fileDetails"])["fileDetails"];
                fileId = (string)details["fileId"];
                fileVersion = (int)details["version"];
            });
            Test("GlobalFileV3.GetFileInfo", () => ExpectOk(Wait(ctx, cb => gfv3.SysGetFileInfo(fileId, cb))));
            Test("GlobalFileV3.GetFileInfoSimple", () => ExpectOk(Wait(ctx, cb => gfv3.SysGetFileInfoSimple("s2s_test_folder/" + folder, "s2s_test_file.txt", cb))));
            Test("GlobalFileV3.CheckFilenameExists", () => ExpectOk(Wait(ctx, cb => gfv3.SysCheckFilenameExists("s2s_test_folder/" + folder, "s2s_test_file.txt", cb))));
            Test("GlobalFileV3.CheckFullpathFilenameExists", () => ExpectOk(Wait(ctx, cb => gfv3.SysCheckFullpathFilenameExists("s2s_test_folder/" + folder + "/s2s_test_file.txt", cb))));
            Test("GlobalFileV3.GetGlobalCDNUrl", () => ExpectOk(Wait(ctx, cb => gfv3.SysGetGlobalCDNUrl(fileId, cb))));
            Test("GlobalFileV3.CopyGlobalFile", () => ExpectOk(Wait(ctx, cb => gfv3.SysCopyGlobalFile(fileId, fileVersion, treeId, -1, "s2s_file_copy.txt", true, cb))));
            Test("GlobalFileV3.MoveGlobalFile", () => ExpectOk(Wait(ctx, cb => gfv3.SysMoveGlobalFile(fileId, fileVersion, treeId, -1, "s2s_file_moved.txt", true, cb))));
            Test("GlobalFileV3.RenameFolder", () => ExpectOk(Wait(ctx, cb => gfv3.SysRenameFolder(treeId, -1, renamed, cb))));
            Test("GlobalFileV3.DeleteGlobalFiles", () => ExpectOk(Wait(ctx, cb => gfv3.SysDeleteGlobalFiles(treeId, "s2s_test_folder/" + renamed, -1, true, cb))));
            Test("GlobalFileV3.DeleteFolder", () => ExpectOk(Wait(ctx, cb => gfv3.SysDeleteFolder(treeId, "s2s_test_folder/" + renamed, -1, true, cb))));

            // Not a test: removes this run's folder if a case failed before DeleteFolder.
            foreach (var name in new[] { folder, renamed })
            {
                string path = "s2s_test_folder/" + name;
                var found = Wait(ctx, cb => gfv3.SysLookupFolder(path, cb));
                if (Status(found) != 200) continue;
                var id = Data(found).TryGetValue("treeId", out var t) ? t as string : null;
                if (!string.IsNullOrEmpty(id)) Wait(ctx, cb => gfv3.SysDeleteFolder(id, path, -1, true, cb));
            }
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

            public BrainCloudS2S Context()
            {
                var ctx = new BrainCloudS2S();
                ctx.Init("00000", "canned", "canned", false, "http://localhost:1/s2sdispatcher");
                ctx.LoggingEnabled = true;
                ctx.TransportHook = Respond;
                return ctx;
            }

            string Respond(string packetJson)
            {
                var packet = Parse(packetJson);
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

        // ---------------------------------------------------------------- harness

        static void Test(string name, Action body)
        {
            currentTestName = name;
            Console.WriteLine("\n-----" + name + " START-----");
            try
            {
                body();
                Console.WriteLine("\n----- PASS -----");
            }
            catch (Exception e)
            {
                failures++;
                Console.WriteLine("\nTESTS FAIL - " + name + " - " + e.Message.Replace('\n', ' '));
            }
        }

        static BrainCloudS2S NewContext(bool autoAuth = false, string secret = null)
        {
            var ctx = new BrainCloudS2S();
            ctx.Init(appId, serverName, secret ?? serverSecret, autoAuth, s2sUrl);
            ctx.LoggingEnabled = true;
            return ctx;
        }

        static void Pump(BrainCloudS2S ctx, Func<bool> done, int timeoutMs = 20000)
        {
            var sw = Stopwatch.StartNew();
            while (!done())
            {
                if (sw.ElapsedMilliseconds > timeoutMs)
                {
                    if (timeoutMs >= 1000) throw new Exception("Timed out");
                    return;
                }
                ctx.RunCallbacks();
                Thread.Sleep(16);
            }
        }

        static Dictionary<string, object> Wait(BrainCloudS2S ctx, Action<BrainCloudS2S.S2SCallback> send)
        {
            string response = null;
            send(r => response = r);
            Pump(ctx, () => response != null);
            return Parse(response);
        }

        static Dictionary<string, object> Auth(BrainCloudS2S ctx) => Wait(ctx, cb => ctx.Authenticate(cb));
        static Dictionary<string, object> Call(BrainCloudS2S ctx, string json) => Wait(ctx, cb => ctx.Request(json, cb));

        static List<Dictionary<string, object>> CallAll(BrainCloudS2S ctx, params string[] requests)
        {
            var results = new Dictionary<string, object>[requests.Length];
            int done = 0;
            for (int i = 0; i < requests.Length; i++)
            {
                int index = i;
                ctx.Request(requests[i], r => { results[index] = Parse(r); done++; });
            }
            Pump(ctx, () => done == requests.Length);
            return new List<Dictionary<string, object>>(results);
        }

        // All succeed and come back in send order.
        static void ExpectInOrder(BrainCloudS2S ctx, params string[] timeReads)
        {
            long last = 0;
            foreach (var r in CallAll(ctx, timeReads))
            {
                ExpectOk(r);
                long t = Convert.ToInt64(Data(r)["server_time"]);
                Expect(t >= last, "responses out of order");
                last = t;
            }
        }

        static Dictionary<string, object> Parse(string json)
        {
            Expect(!string.IsNullOrEmpty(json), "empty response");
            var d = JsonReader.Deserialize(json) as Dictionary<string, object>;
            Expect(d != null, "response not a JSON object: " + json);
            return d;
        }

        static Dictionary<string, object> Data(Dictionary<string, object> r) => (Dictionary<string, object>)r["data"];
        static int Status(Dictionary<string, object> r) => r.ContainsKey("status") ? Convert.ToInt32(r["status"]) : 0;
        static int Reason(Dictionary<string, object> r) => r.ContainsKey("reason_code") ? Convert.ToInt32(r["reason_code"]) : 0;

        static void Expect(bool condition, string message)
        {
            if (!condition) throw new Exception(message);
        }

        static void ExpectOk(Dictionary<string, object> r) => Expect(Status(r) == 200, "status " + Status(r) + ": " + JsonWriter.Serialize(r));
        static void ExpectFail(Dictionary<string, object> r) => Expect(Status(r) != 200, "expected a failure, got 200");

        static void WithEnv(string name, string value, Action body)
        {
            string old = Environment.GetEnvironmentVariable(name);
            Environment.SetEnvironmentVariable(name, value);
            try { body(); }
            finally { Environment.SetEnvironmentVariable(name, old); }
        }

        // Captures Console output for body; echo=false keeps opted-in secrets out of CI logs.
        static void CaptureConsole(Action<StringWriter> body, bool echo = true)
        {
            var original = Console.Out;
            var log = new StringWriter();
            Console.SetOut(log);
            try { body(log); }
            finally
            {
                Console.SetOut(original);
                if (echo) Console.Write(log.ToString());
            }
        }

        static void LoadIds()
        {
            foreach (var line in File.ReadAllLines("ids.txt"))
            {
                if (line.StartsWith("s2sUrl=")) s2sUrl = line.Substring("s2sUrl=".Length).Trim();
                else if (line.StartsWith("appId=")) appId = line.Substring("appId=".Length).Trim();
                else if (line.StartsWith("serverSecret=")) serverSecret = line.Substring("serverSecret=".Length).Trim();
                else if (line.StartsWith("serverName=")) serverName = line.Substring("serverName=".Length).Trim();
            }
        }
    }
}
