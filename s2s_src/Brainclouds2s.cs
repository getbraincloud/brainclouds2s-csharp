//----------------------------------------------------
// brainCloud client source code
// Copyright 2026 bitHeads, inc.
//----------------------------------------------------
#if ((UNITY_5_3_OR_NEWER) && !UNITY_WEBPLAYER && (!UNITY_IOS || ENABLE_IL2CPP)) || UNITY_2018_3_OR_NEWER
#define USE_WEB_REQUEST //Comment out to force use of old WWW class on Unity 5.3+
#else
#define DOT_NET
#endif

using System;
using System.Collections.Generic;
using System.Text;
#if DOT_NET
using System.Net;
using System.Threading;
#endif
#if USE_WEB_REQUEST
using UnityEngine.Networking;
using UnityEngine;
#endif
using System.IO;
using System.Collections;
using System.Runtime.Serialization;
using BrainCloud.JsonFx.Json;

public class BrainCloudS2S
{

    private static string VERSION = "6.1.0";
    private static int NO_PACKET_EXPECTED = -1;
    private static int SERVER_SESSION_EXPIRED = 40365;
    private static int MAX_SESSION_RETRIES = 3;
    private static int CLIENT_NETWORK_ERROR = 900;
    private static int NETWORK_ERROR_REASON = 90001;
    private static string DEFAULT_S2S_URL = "https://api.braincloudservers.com/s2sdispatcher";
    public string ServerURL
    {
        get; private set;
    }
    public string AppId
    {
        get; private set;
    }
    public string ServerSecret
    {
        get; private set;
    }
    public string ServerName
    {
        get; private set;
    }
    public string SessionId
    {
        get; private set;
    }
    public bool IsInitialized
    {
        get; private set;
    }
    public bool LoggingEnabled
    {
        get; set;
    }
    public BrainCloudS2SGlobalFileV3 GlobalFileV3
    {
        get; private set;
    }

    public enum State
    {
        Authenticated,
        Authenticating,
        Disconnected
    }

    /**
     * Test seam: receives each outgoing packet and returns the response body to process
     * in place of the network. Return null to send the packet for real.
     */
    public Func<string, string> TransportHook
    {
        get; set;
    }

    private static readonly string[] _sensitiveKeys = { "secretKey", "serverSecret", "ApiKey", "secret", "token", "X-RTT-SECRET", "sessionId" };
    private bool _showSecretLogs = false;

    private long _packetId = 0;
    private long _heartbeatSeconds = 1800; //Default to 30 mins
    private State _state = State.Disconnected;
    private bool _autoAuth = false;
    private TimeSpan _heartbeatTimer;
    private DateTime _lastHeartbeat;
    private ArrayList _requestQueue = new ArrayList();
    private ArrayList _waitingForAuthRequestQueue = new ArrayList();
    private Brainclouds2sRttComms _rttComms;
    public delegate void S2SCallback(string responseString);
    S2SRequest activeRequest;
    private bool _inFlight = false;
    private string _pendingResponse = null;
    private int _sessionRetryCount = 0;
    private bool _activeHadSession = false;

    public struct S2SRequest
    {
#if DOT_NET
        public HttpWebRequest request;
#endif
#if USE_WEB_REQUEST
        public UnityWebRequest request;
#endif
        public string requestData;
        public S2SCallback callback;
        public bool isAuth;
        public bool isReauth;
    }

    /**
        * Initialize brainclouds2s context
        *
        * @param appId Application ID
        * @param serverName Server name
        * @param serverSecret Server secret key
        * @param autoAuth automatic authentication with braincloud
        */
    public void Init(string appId, string serverName, string serverSecret, bool autoAuth)
    {
        Init(appId, serverName, serverSecret, autoAuth, DEFAULT_S2S_URL);
    }

    /**
    * Initialize brainclouds2s context
    *
    * @param appId Application ID
    * @param serverName Server name
    * @param serverSecret Server secret key
    * @param serverUrl The server URL to send the request to. Defaults to the
    * default brainCloud portal
    */
    public void Init(string appId, string serverName, string serverSecret, bool autoAuth, string serverUrl)
    {
        _packetId = 0;
        IsInitialized = true;
        ServerURL = serverUrl;
        AppId = appId;
        ServerSecret = serverSecret;
        ServerName = serverName;
        _autoAuth = autoAuth;
        SessionId = null;
        activeRequest.request = null;
        _inFlight = false;
        _pendingResponse = null;
        _sessionRetryCount = 0;
        _heartbeatTimer = TimeSpan.FromSeconds(_heartbeatSeconds);

        if (_rttComms == null)
        {
            _rttComms = new Brainclouds2sRttComms();
        }

        GlobalFileV3 = new BrainCloudS2SGlobalFileV3(this);
        GlobalFileV3.Init(serverUrl);

        LogString($"Initialized S2S {{\"appId\":\"{appId}\",\"serverName\":\"{serverName}\",\"serverSecret\":\"{serverSecret}\",\"serverUrl\":\"{serverUrl}\",\"uploadUrl\":\"{GlobalFileV3.UploadURL}\"}}");
    }

    /**
    * Authenticate with brainCloud
    */
    public void Authenticate()
    {
        Authenticate(null);
    }

    /**
    * Send an S2S request.
    *
    * @param json S2S operation to be sent as a string
    * @param callback Callback function
    */
    public void Request(string jsonRequestData, S2SCallback callback)
    {
        if (_autoAuth == true)
        {
            if (_state == State.Disconnected) // only one auth in flight
            {
                Authenticate();
            }
        }
        if (_state == State.Authenticating) // held until the auth result
        {
            S2SRequest nonAuthRequest = new S2SRequest();
            nonAuthRequest.requestData = jsonRequestData;
            nonAuthRequest.callback = callback;

            _waitingForAuthRequestQueue.Add(nonAuthRequest);
        }
        else
        {
            // a manual context that hasn't authenticated sends without a session, so the server fails it
            QueueRequest(jsonRequestData, callback);
        }
    }

    /**
    * Send an S2S request.
    *
    * @param json S2S operation to be sent as a string
    * @param callback Callback function
    */
    public void Request(Dictionary<string, object> jsonRequestData, S2SCallback callback)
    {
        Request(JsonWriter.Serialize(jsonRequestData), callback);
    }

    // Requests are sent one at a time from the head of the queue by RunCallbacks.
    public void QueueRequest(string jsonRequestData, S2SCallback callback)
    {
        S2SRequest req = new S2SRequest();
        req.requestData = jsonRequestData;
        req.callback = callback;
        QueueRequest(req, false);
    }

    private void QueueRequest(S2SRequest req, bool atHead)
    {
        LogString("[S2S] Queuing request: " + req.requestData);
        if (atHead)
        {
            _requestQueue.Insert(0, req);
        }
        else
        {
            _requestQueue.Add(req);
        }
    }

    private string CreatePacket(string packetData)
    {
        //form the packet
        string packetDataString = "{\"packetId\":" + (int)_packetId;
        if (SessionId != null)
        {
            if (SessionId.Length != 0)
            {
                packetDataString += ",\"sessionId\":\"" + SessionId + "\"";
            }
        }
        if (AppId != null)
        {
            packetDataString += ",\"appId\":\"" + AppId + "\"";
        }
        packetDataString += ",\"messages\":[" + packetData + "]}";

        _packetId++;

        return packetDataString;
    }
    // Packs the head of the queue with the current session and sends it.
    private void SendActiveRequest()
    {
        activeRequest = (S2SRequest)_requestQueue[0];
        if (activeRequest.isAuth)
        {
            _packetId = 0;
        }
        _activeHadSession = !string.IsNullOrEmpty(SessionId);
        string packet = CreatePacket(activeRequest.requestData);
        _inFlight = true;

        LogString("Sending Request: " + packet + " to url " + ServerURL);

        try
        {
            if (TransportHook != null)
            {
                _pendingResponse = TransportHook(packet);
                if (_pendingResponse != null) return;
            }

            byte[] byteArray = Encoding.UTF8.GetBytes(packet);
#if DOT_NET
            HttpWebRequest httpRequest = (HttpWebRequest)WebRequest.Create(ServerURL);
            httpRequest.Method = "POST";
            httpRequest.ContentType = "application/json; charset=utf-8";
            httpRequest.ContentLength = byteArray.Length;
            activeRequest.request = httpRequest;
            using (Stream requestStream = httpRequest.GetRequestStream())
            {
                requestStream.Write(byteArray, 0, byteArray.Length);
            }
#endif
#if USE_WEB_REQUEST
            UnityWebRequest httpRequest = UnityWebRequest.Post(ServerURL, new Dictionary<string, string>());
            httpRequest.SetRequestHeader("Content-Type", "application/json; charset=utf-8");
            httpRequest.uploadHandler = new UploadHandlerRaw(byteArray);
            activeRequest.request = httpRequest;
            httpRequest.SendWebRequest();
#endif
        }
        catch (Exception e)
        {
            _pendingResponse = NetworkError(e.Message);
        }
    }

    // Returns the active request's response body once it has one, else null.
    private string PollActiveResponse()
    {
        if (_pendingResponse != null)
        {
            string pending = _pendingResponse;
            _pendingResponse = null;
            return pending;
        }
#if DOT_NET
        HttpWebResponse response;
        try
        {
            response = (HttpWebResponse)activeRequest.request.GetResponse();
        }
        catch (WebException e) when (e.Response != null)
        {
            response = (HttpWebResponse)e.Response; // 4xx/5xx still carry a JSON body, e.g. packet-level 40365
        }
        catch (Exception e)
        {
            return NetworkError(e.Message);
        }
        using (response)
        {
            string body = ReadResponseBody(response);
            return string.IsNullOrEmpty(body) ? NetworkError("HTTP " + (int)response.StatusCode) : body;
        }
#endif
#if USE_WEB_REQUEST
        UnityWebRequest request = activeRequest.request;
        if (!request.isDone) return null;
        string body = request.downloadHandler != null ? request.downloadHandler.text : null;
        if (string.IsNullOrEmpty(body)) body = NetworkError(request.error);
        request.Dispose();
        return body;
#endif
    }

    private void HandleResponse(string responseString)
    {
        _inFlight = false;
        activeRequest.request = null;

        Dictionary<string, object> result = ExtractResult(responseString);

        // only a request sent with a session can have it expire
        if (!activeRequest.isAuth && _activeHadSession && IsSessionExpired(result) && _sessionRetryCount < MAX_SESSION_RETRIES)
        {
            _sessionRetryCount++;
            LogString("S2S session expired, re-authenticating (retry " + _sessionRetryCount + ")");
            ResetSession();
            QueueAuthenticate(null, true); // goes ahead of the expired request, which is resent after
            return;
        }

        _requestQueue.RemoveAt(0);
        if (!activeRequest.isAuth)
        {
            _sessionRetryCount = 0;
        }

        string json = JsonWriter.Serialize(result);
        LogString((GetInt(result, "status") == 200 ? "S2S Response: " : "S2S Failed: ") + json);

        if (activeRequest.isAuth)
        {
            OnAuthResult(result, json, activeRequest.isReauth);
        }
        if (activeRequest.callback != null)
        {
            activeRequest.callback(json);
        }
    }

    // The message when there is one, else the packet.
    private static Dictionary<string, object> ExtractResult(string responseString)
    {
        Dictionary<string, object> packet = null;
        try
        {
            packet = JsonReader.Deserialize(responseString) as Dictionary<string, object>;
        }
        catch (Exception) { }

        if (packet == null)
        {
            return (Dictionary<string, object>)JsonReader.Deserialize(NetworkError("Invalid response: " + responseString));
        }
        if (packet.TryGetValue("messageResponses", out object messages) && messages is Array messageArray && messageArray.Length > 0)
        {
            if (messageArray.GetValue(0) is Dictionary<string, object> message) return message;
        }
        return packet;
    }

    private static bool IsSessionExpired(Dictionary<string, object> result)
    {
        return GetInt(result, "status") != 200 && GetInt(result, "reason_code") == SERVER_SESSION_EXPIRED;
    }

    private static int GetInt(Dictionary<string, object> dict, string key)
    {
        if (dict == null || !dict.TryGetValue(key, out object value)) return 0;
        try { return Convert.ToInt32(value); }
        catch (Exception) { return 0; }
    }

    private static string NetworkError(string message)
    {
        return JsonWriter.Serialize(new Dictionary<string, object>
        {
            { "status", CLIENT_NETWORK_ERROR },
            { "reason_code", NETWORK_ERROR_REASON },
            { "status_message", message ?? "Network error" }
        });
    }

    // Drops the session but leaves RTT and uploads alone; the heartbeat stops with the state.
    private void ResetSession()
    {
        _state = State.Disconnected;
        SessionId = null;
        _packetId = 0;
    }

    private void ResetHeartbeat()
    {
        _lastHeartbeat = DateTime.Now;
    }

    public void Authenticate(S2SCallback callback)
    {
        QueueAuthenticate(callback, false);
    }

    private void QueueAuthenticate(S2SCallback callback, bool isReauth)
    {
        LogString("[S2S] Authenticating");
        _state = State.Authenticating;
        S2SRequest req = new S2SRequest();
        req.requestData = "{\"service\":\"authenticationV2\",\"operation\":\"AUTHENTICATE\",\"data\":{\"appId\":\"" + AppId + "\",\"serverName\":\"" + ServerName + "\",\"serverSecret\":\"" + ServerSecret + "\"}}";
        req.callback = callback;
        req.isAuth = true;
        req.isReauth = isReauth;
        QueueRequest(req, isReauth);
    }

    public void SendHeartbeat(S2SCallback callback)
    {
        if (SessionId != null)
        {
            string jsonHeartbeatString = "{\"service\":\"heartbeat\",\"operation\":\"HEARTBEAT\"}";
            QueueRequest(jsonHeartbeatString, callback);
        }
    }

#if DOT_NET
    private string ReadResponseBody(HttpWebResponse response)
    {
        Stream receiveStream = response.GetResponseStream();                        // Get the stream associated with the response.
        StreamReader readStream = new StreamReader(receiveStream, Encoding.UTF8);   // Pipes the stream to a higher level stream reader with the required encoding format.
        return readStream.ReadToEnd();
    }
#endif

    /**
     * Control whether sensitive fields (serverSecret, token, etc.) are shown in logs.
     * When false (default), those values are replaced with [REDACTED].
     */
    public void ShowSecretLogs(bool enabled)
    {
        _showSecretLogs = enabled;
    }

    private string RedactSecretKeys(string s)
    {
        foreach (var key in _sensitiveKeys)
        {
            string search = "\"" + key + "\":\"";
            int keyStart = s.IndexOf(search, StringComparison.Ordinal);
            while (keyStart >= 0)
            {
                int valueStart = keyStart + search.Length;
                int valueEnd = s.IndexOf('"', valueStart);
                if (valueEnd < 0) break;
                s = s.Substring(0, valueStart) + "[REDACTED]" + s.Substring(valueEnd);
                keyStart = s.IndexOf(search, valueStart + 10, StringComparison.Ordinal);
            }
        }
        return s;
    }

    public void LogString(string s)
    {
        if (LoggingEnabled)
        {
            if (!_showSecretLogs) s = RedactSecretKeys(s);
#if DOT_NET
            Console.WriteLine("\n#S2S " + s);
#endif
#if USE_WEB_REQUEST
            Debug.Log("\n#S2S " + s);
#endif
        }
    }

    public void RunCallbacks()
    {
        if (!_inFlight)
        {
            if (_requestQueue.Count != 0)
            {
                SendActiveRequest();
            }
        }
        else
        {
            string responseString = PollActiveResponse();
            if (responseString != null)
            {
                HandleResponse(responseString);
            }
        }

        GlobalFileV3.RunCallbacks();

        //do a heartbeat if necessary.
        if (_state == State.Authenticated)
        {
            if (DateTime.Now.Subtract(_lastHeartbeat) >= _heartbeatTimer)
            {
                SendHeartbeat(OnHeartbeatCallback);
                ResetHeartbeat();
            }
        }

        if (_rttComms != null && _rttComms.InquireRTTStatusForUpdate())
        {
            _rttComms.RunCallbacks();
        }
    }

    /**
    * Terminate current session from server.
    * (New Session will automatically be created on next request)
    */
    public void Disconnect()
    {
        _state = State.Disconnected;
        SessionId = null;
        _packetId = 0;
        GlobalFileV3.Disconnect();
        DisableRTT();
    }

    // Runs before the auth request's own callback.
    private void OnAuthResult(Dictionary<string, object> result, string json, bool isReauth)
    {
        Dictionary<string, object> data = null;
        if (result.TryGetValue("data", out object dataObj)) data = dataObj as Dictionary<string, object>;

        if (GetInt(result, "status") == 200 && data != null && data.ContainsKey("sessionId"))
        {
            SessionId = (string)data["sessionId"];
            if (data.ContainsKey("heartbeatSeconds"))
            {
                _heartbeatSeconds = GetInt(data, "heartbeatSeconds");
            }

            ResetHeartbeat();
            _state = State.Authenticated;

            ArrayList waiting = new ArrayList(_waitingForAuthRequestQueue);
            _waitingForAuthRequestQueue.Clear();
            foreach (S2SRequest req in waiting)
            {
                Request(req.requestData, req.callback);
            }
            return;
        }

        // Nothing waiting on this auth can run without a session; a failed re-auth also fails the expired request and everything behind it.
        _state = State.Disconnected;
        _sessionRetryCount = 0;
        ArrayList failed = new ArrayList();
        if (isReauth)
        {
            failed.AddRange(_requestQueue);
            _requestQueue.Clear();
        }
        failed.AddRange(_waitingForAuthRequestQueue);
        _waitingForAuthRequestQueue.Clear();
        foreach (S2SRequest req in failed)
        {
            if (req.callback != null) req.callback(json);
        }
    }

    public void OnHeartbeatCallback(string responseString)
    {
        Dictionary<string, object> response = (Dictionary<string, object>)JsonReader.Deserialize(responseString);
        if (response != null)
        {
            if (response.ContainsKey("status"))
            {
                if ((int)response["status"] == 200)
                {
                    return;
                }
            }
        }
        Disconnect();
    }

    /// <summary>
    /// Returns true if RTT connection status is connected
    /// </summary>
    public bool IsRTTEnabled()
    {
        if (_rttComms == null)
        {
            LogString("Please initialize first before checking if RTT is enabled.");
            return false;
        }
        return _rttComms.IsRTTEnabled();
    }

    /// <summary>
    /// Enables Real Time event for this session.
    /// Real Time events are disabled by default.
    ///
    /// This function will first call requestClientConnection, then connect to the address
    /// </summary>
    /// <param name="callback">Callback for after we connect to the address.</param>
    public void EnableRTT(S2SCallback callback)
    {
        if (_rttComms != null)
        {
            _rttComms.EnableRTT(callback, this);
        }
        else
        {

            LogString("You need to initialize first before checking if RTT is enabled.");
        }
    }

    /// <summary>
    /// Disables Real Time event for this session.
    /// </summary>
    public void DisableRTT()
    {
        if (_rttComms != null)
        {
            _rttComms.DisableRTT();
        }
        else
        {

            LogString("You need to initialize and EnableRTT first before disabling RTT.");
        }
    }

    /// <summary>
    /// Send a raw packet to the main channel.
    /// Must call RegisterRTTRawCallback() and ConnectToChannel() before sending anything,
    /// otherwise you won't receive callbacks for Raw Packets.
    /// </summary>
    /// <param name="in_jsonData">JSON Data to send</param>
    public void SendRawRTTPacket(Dictionary<string, object> in_jsonData)
    {
        _rttComms.SendRawRTTPacket(in_jsonData);
    }

    /// <summary>
    /// Register to receive Raw Callbacks with RTT.
    /// After registering and ConnectToChannel() you can call SendRawRTTPacket().
    /// </summary>
    /// <param name="callback"></param>
    public void RegisterRTTRawCallback(Brainclouds2sRttComms.RTTCallback callback)
    {
        if (_rttComms != null && callback != null)
        {
            _rttComms.RegisterRTTRawCallback(callback);
        }
        else
        {

            LogString("You need to initialize and EnableRTT first before registering the callback");
        }
    }

    /// <summary>
    /// Removing the registered RTTRawCallback.
    /// </summary>
    public void DeregisterRTTRawCallback()
    {
        if (_rttComms != null)
        {
            _rttComms.DeregisterRTTRawCallback();
        }
    }

    /// <summary>
    /// Channel to connect for subscribing raw callbacks.
    /// </summary>
    /// <param name="in_channel">Used to connect to a channel with. IE: {AppID}:sl:mysyschannel</param>
    /// <param name="callback">Callback for channel connecting.</param>
    public void ConnectToChannel(string in_channel, S2SCallback callback)
    {
        if (_rttComms != null)
        {
            if (_rttComms.IsRTTEnabled())
            {
                _rttComms.ConnectToChannel(in_channel, callback);
            }
        }
    }
}
