using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using BrainCloud.JsonFx.Json;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace Tests.PlayMode
{
    /*
     * TestFixtureBase is mainly used
     *  - Hold braincloud init parameters
     *  - Set up UnityTests
     *  - Tear down UnityTests
     *  - Handle console logging
     *  - Load Id's from file with a given path with "pathToIds" string variable
     */
    public class TestFixtureBase : MonoBehaviour
    {
        public string ServerUrl;
        public string AppId;
        public string Secret;
        public string Version;
        public string ChildAppId;
        public string ChildSecret;
        public string ParentLevel;
        public string PeerName;
        public string SupportsCompression;
        public string ServerName;
        public string ServerSecret;
        public string S2S_URL;

        protected GameObject _gameObject;
        protected TestContainer _tc;
        protected bool _isRunning;
        private string pathToIds;

        protected string username = "UnityTestUser";
        protected string password = "testPass";
        protected bool forceCreate = true;

        private JsonWriterSettings _writerSettings = new JsonWriterSettings
        {
            PrettyPrint = true,
            Tab = "  "
        };

        [TearDown]
        public virtual void TearDown()
        {
            Debug.Log("Tearing Down....");
            if (_tc.context.IsRTTEnabled())
            {
                _tc.context.DisableRTT();
                _tc.context.RunCallbacks();
            }
            _tc.CleanUp();

            //Destroy(_tc.context);
            var listOfContainers = FindObjectsOfType<Transform>();
            foreach (Transform container in listOfContainers)
            {
                if (container.name.Contains("TestingContainer"))
                {
                    Destroy(container.gameObject);
                }
            }

            _tc = null;
        }

        [SetUp]
        public void SetUp()
        {
            Debug.Log("Setting Up......");

            LoadIds();
            _gameObject = Instantiate(new GameObject("TestingContainer"), Vector3.zero, Quaternion.identity);
            _tc = _gameObject.AddComponent<TestContainer>();

            Dictionary<string, string> secretMap = new Dictionary<string, string>();
            secretMap.Add(AppId, Secret);
            secretMap.Add(ChildAppId, ChildSecret);

            _tc.context = new BrainCloudS2S();
            _tc.context.Init(AppId, ServerName, ServerSecret, false, S2S_URL);
            _tc.context.LoggingEnabled = true;

            /*_tc.bcWrapper = _gameObject.AddComponent<BrainCloudWrapper>();
            _tc.bcWrapper.InitWithApps(ServerUrl, AppId, secretMap, Version);
            
            _tc.bcWrapper.Client.EnableLogging(true);
            _tc.bcWrapper.Client.RegisterLogDelegate(HandleLog);*/
        }

        /// <summary>
        /// Routine loads up brainCloud configuration info from "tests/ids.txt" (hopefully)
        /// in a platform agnostic way.
        /// </summary>
        private void LoadIds()
        {
#if UNITY_WINDOWS || UNITY_EDITOR_WIN
                pathToIds = Application.dataPath.Substring(0, Application.dataPath.LastIndexOf('/')) + "\\ids.txt";
#elif UNITY_MACOS || UNITY_EDITOR_OSX
                pathToIds = Application.dataPath.Substring(0, Application.dataPath.LastIndexOf('/')) + "/ids.txt";
#endif

            using (var reader = new StreamReader(pathToIds))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.StartsWith("serverUrl="))
                    {
                        ServerUrl = line.Substring(("serverUrl=").Length);
                        ServerUrl.Trim();
                    }
                    else if (line.StartsWith("appId="))
                    {
                        AppId = line.Substring(("appId=").Length);
                        AppId.Trim();
                    }
                    else if (line.StartsWith("secret="))
                    {
                        Secret = line.Substring(("secret=").Length);
                        Secret.Trim();
                    }
                    else if (line.StartsWith("version="))
                    {
                        Version = line.Substring(("version=").Length);
                        Version.Trim();
                    }
                    else if (line.StartsWith("childAppId="))
                    {
                        ChildAppId = line.Substring(("childAppId=").Length);
                        ChildAppId.Trim();
                    }
                    else if (line.StartsWith("childSecret="))
                    {
                        ChildSecret = line.Substring(("childSecret=").Length);
                        ChildSecret.Trim();
                    }
                    else if (line.StartsWith("parentLevelName="))
                    {
                        ParentLevel = line.Substring(("parentLevelName=").Length);
                        ParentLevel.Trim();
                    }
                    else if (line.StartsWith("peerName="))
                    {
                        PeerName = line.Substring(("peerName=").Length);
                        PeerName.Trim();
                    }
                    else if (line.StartsWith("supportsCompression="))
                    {
                        SupportsCompression = line.Substring(("supportsCompression=").Length);
                        SupportsCompression.Trim();
                    }
                    else if (line.StartsWith("serverName="))
                    {
                        ServerName = line.Substring(("serverName=").Length);
                        ServerName.Trim();
                    }
                    else if (line.StartsWith("serverSecret="))
                    {
                        ServerSecret = line.Substring(("serverSecret=").Length);
                        ServerSecret.Trim();
                    }
                    else if (line.StartsWith("s2sUrl="))
                    {
                        S2S_URL = line.Substring(("s2sUrl=").Length);
                        S2S_URL.Trim();
                    }
                }
            }
        }

        /// <summary>
        /// Pretty prints outgoing and incoming log messages
        /// </summary>
        /// <param name="message">Log message</param>
        protected void HandleLog(string message)
        {
            if (message.StartsWith("#BCC"))
            {
                string outPrefix = "#BCC OUTGOING: ";
                string inPrefix = "#BCC INCOMING: ";

                string prefix = "";

                if (message.StartsWith(outPrefix))
                {
                    prefix = outPrefix;
                    message = message.Substring(outPrefix.Length);
                }
                else if (message.StartsWith(inPrefix))
                {
                    prefix = inPrefix;
                    message = message.Substring(inPrefix.Length);
                }

                try
                {
                    var data = JsonReader.Deserialize(message);
                    var sb = new StringBuilder();
                    var writer = new JsonWriter(sb, _writerSettings);
                    writer.Write(data);
                    message = sb.ToString();
                }
                catch (JsonDeserializationException e)
                {
                    Debug.Log(e.Message);
                }

                message = string.Format("\r\n{0}\r\n{1}", prefix, message);
            }
            Debug.Log(message);
        }

        // ---- S2S test catalogue helpers (scripts/s2slibs/README.md)

        protected const string TIME_READ = "{\"service\":\"time\",\"operation\":\"READ\"}";
        protected const string BAD_OPERATION = "{\"service\":\"time\",\"operation\":\"REAAAD\"}";
        protected const string RUN_SCRIPT = "{\"service\":\"script\",\"operation\":\"RUN\",\"data\":{\"scriptName\":\"AddTwoNumbers\",\"scriptData\":{\"num1\":1,\"num2\":2}}}";
        protected const string UNICODE_TEXT = "Player wysłał(a) ci zaproszenie do znajomych 日本語";
        protected const string UNICODE_SCRIPT = "{\"service\":\"script\",\"operation\":\"RUN\",\"data\":{\"scriptName\":\"testScript2\",\"scriptData\":{\"profileIds\":[\"Some profile ID\"],\"alertContent\":{\"body\":\"" + UNICODE_TEXT + "\"},\"customData\":{}}}}";
        protected const int SESSION_EXPIRED = 40365;

        // Replaces the fixture's context so TearDown still cleans it up.
        protected BrainCloudS2S NewContext(bool autoAuth = false, string serverSecret = null)
        {
            _tc.context = new BrainCloudS2S();
            _tc.context.Init(AppId, ServerName, serverSecret ?? ServerSecret, autoAuth, S2S_URL);
            _tc.context.LoggingEnabled = true;
            return _tc.context;
        }

        // Pumps the context until done() or the timeout.
        protected IEnumerator Pump(BrainCloudS2S ctx, Func<bool> done, float timeoutSecs = 20)
        {
            var start = DateTime.Now;
            while (!done() && (DateTime.Now - start).TotalSeconds < timeoutSecs)
            {
                ctx.RunCallbacks();
                yield return null;
            }
        }

        protected static Dictionary<string, object> Parse(string json)
        {
            if (string.IsNullOrEmpty(json)) return null;
            try { return JsonReader.Deserialize(json) as Dictionary<string, object>; }
            catch (Exception) { return null; }
        }

        protected static int Status(string json)
        {
            var d = Parse(json);
            return d != null && d.ContainsKey("status") ? Convert.ToInt32(d["status"]) : 0;
        }

        protected static int Reason(string json)
        {
            var d = Parse(json);
            return d != null && d.ContainsKey("reason_code") ? Convert.ToInt32(d["reason_code"]) : 0;
        }

        protected static Dictionary<string, object> Data(string json) => (Dictionary<string, object>)Parse(json)["data"];

        // Response of the last Send/Auth/Call.
        protected string Last;

        protected IEnumerator Send(BrainCloudS2S ctx, Action<BrainCloudS2S.S2SCallback> send)
        {
            Last = null;
            send(r => Last = r);
            yield return Pump(ctx, () => Last != null);
        }

        protected IEnumerator Auth(BrainCloudS2S ctx) => Send(ctx, cb => ctx.Authenticate(cb));
        protected IEnumerator Call(BrainCloudS2S ctx, string json) => Send(ctx, cb => ctx.Request(json, cb));

        // Responses of the last CallAll, in request order.
        protected string[] Results;

        protected IEnumerator CallAll(BrainCloudS2S ctx, params string[] requests)
        {
            Results = new string[requests.Length];
            int done = 0;
            for (int i = 0; i < requests.Length; i++)
            {
                int index = i;
                ctx.Request(requests[i], r => { Results[index] = r; done++; });
            }
            yield return Pump(ctx, () => done == requests.Length);
        }

        protected void LogResults(string errorMessage, bool testPassed)
        {
            if (testPassed)
            {
                Debug.Log($"Test passed");
                Assert.True(true);
            }
            else
            {
                Debug.Log($"ERROR: {errorMessage}");
                if (_tc.m_statusMessage != null && _tc.m_statusMessage.Contains("{"))
                {
                    Debug.Log($"Json Error: {_tc.m_statusMessage}");
                }

                Assert.True(false);
            }
        }
    }
}