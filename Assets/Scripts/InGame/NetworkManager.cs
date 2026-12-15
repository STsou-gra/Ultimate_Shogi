using UnityEngine;
using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Collections.Generic;

// 自作サーバー（ShogiServer）とのオンライン対戦の通信。
// 展示（オフライン／ローカル完結）のため、次のときだけ通信する：
//  ・ExhibitionConfig.OfflineOnly が false（展示の設定でオフライン専用にしていない）
//  ・connectOnStart が true、または UI から ConnectToServer() を呼んだ
// 接続は別スレッドで行い、connectTimeoutMs で打ち切る（会場の回線が悪くても画面は止まらない）。
// IsOnlineMatch は「オンラインを使う」かつ「接続中」のときだけ true。接続できない・途中で切れたときは
// そのまま同じ PC のローカル対局として続く（GameSystem は IsOnlineMatch だけを見て分岐する）
public class NetworkManager : MonoBehaviour
{
    private static NetworkManager instance;
    public static NetworkManager Instance => instance;

    [Header("Network Settings")]
    [SerializeField] private string serverAddress = "127.0.0.1";
    [SerializeField] private int serverPort = 7777;
    [Tooltip("起動時に自動で接続するか（展示では false。ExhibitionConfig.OfflineOnly が true なら常に接続しない）")]
    [SerializeField] private bool connectOnStart = false;
    [Tooltip("接続を待つ時間の上限（ミリ秒）。これを過ぎたらオフラインで続ける")]
    [SerializeField] private int connectTimeoutMs = 2000;

    private TcpClient socket;
    private NetworkStream stream;
    private StreamReader reader;
    private StreamWriter writer;
    private Thread receiveThread;
    private volatile bool isConnected = false;
    private volatile bool connecting = false;

    // メインスレッドで処理するためのメッセージキュー
    private Queue<string> messageQueue = new Queue<string>();
    private object queueLock = new object();

    public PlayerType MyPlayerType { get; private set; } = PlayerType.Player1; // サーバーから割り当てられる
    // オンライン対戦を使うと決めたか（ConnectToServer で true。展示のオフライン専用では常に false）
    public bool OnlineRequested { get; set; }
    public bool IsConnected => isConnected;

    // オンライン対戦中か：オンラインを使うと決めていて、実際にサーバーにつながっているときだけ true。
    // つながっていなければ（接続失敗・切断・オフライン専用）ローカル対局として動く
    public bool IsOnlineMatch
    {
        get => OnlineRequested && isConnected && !ExhibitionConfig.OfflineOnly;
        set => OnlineRequested = value;
    }

    void Awake()
    {
        if (instance == null)
        {
            instance = this;
            DontDestroyOnLoad(gameObject);
        }
        else
        {
            Destroy(gameObject);
        }
    }

    void Start()
    {
        // 開発・テスト用の自動接続（connectOnStart）。展示ではオフライン専用なので接続しない
        if (connectOnStart) ConnectToServer();
    }

    // サーバーへの接続を始める（別スレッド。待ち時間の上限 connectTimeoutMs）。オフライン専用・WebGL では何もしない
    public void ConnectToServer()
    {
        if (ExhibitionConfig.OfflineOnly)
        {
            Debug.Log("オフライン専用（ExhibitionConfig.offlineOnly）なので、サーバーには接続しません。ローカル対局で動きます。");
            return;
        }
        if (Application.platform == RuntimePlatform.WebGLPlayer)
        {
            Debug.LogWarning("WebGL ではソケット通信が使えないので、ローカル対局で動きます。");
            return;
        }
        if (isConnected || connecting) return;
        OnlineRequested = true;
        connecting = true;
        Thread connectThread = new Thread(ConnectWorker) { IsBackground = true };
        connectThread.Start();
    }

    void ConnectWorker()
    {
        try
        {
            socket = new TcpClient();
            System.Threading.Tasks.Task connect = socket.ConnectAsync(serverAddress, serverPort);
            if (!connect.Wait(connectTimeoutMs) || !socket.Connected)
            {
                throw new TimeoutException($"{connectTimeoutMs} ミリ秒以内に {serverAddress}:{serverPort} へ接続できませんでした");
            }
            stream = socket.GetStream();
            reader = new StreamReader(stream, Encoding.UTF8);
            writer = new StreamWriter(stream, Encoding.UTF8) { AutoFlush = true };

            isConnected = true;
            Debug.Log("サーバーに接続しました。");

            // 受信スレッドの開始
            receiveThread = new Thread(ReceiveLoop);
            receiveThread.IsBackground = true;
            receiveThread.Start();

            // 参加リクエストの送信
            SendJoinRequest();
        }
        catch (Exception e)
        {
            // 接続できなくても進行不能にしない：ローカル対局のまま続ける（Warning にとどめる）
            Exception inner = e is AggregateException ae && ae.InnerException != null ? ae.InnerException : e;
            Debug.LogWarning($"サーバーに接続できませんでした（{inner.Message}）。オフライン（ローカル対局）で続けます。");
            isConnected = false;
            try { if (socket != null) socket.Close(); } catch (Exception) { }
        }
        finally
        {
            connecting = false;
        }
    }

    void Update()
    {
        // メインスレッドで受信メッセージを処理
        string message = null;
        lock (queueLock)
        {
            if (messageQueue.Count > 0)
            {
                message = messageQueue.Dequeue();
            }
        }

        if (message != null)
        {
            ProcessMessage(message);
        }
    }

    private void ReceiveLoop()
    {
        try
        {
            while (isConnected && socket != null && socket.Connected)
            {
                string line = reader.ReadLine();
                if (line == null)
                {
                    Debug.Log("サーバーから切断されました。");
                    break;
                }

                lock (queueLock)
                {
                    messageQueue.Enqueue(line);
                }
            }
        }
        catch (Exception e)
        {
            Debug.Log($"受信終了: {e.Message}");
            if (isConnected) Debug.LogWarning("通信が切れました。以降はローカル対局として続けます。");
        }
        finally
        {
            Disconnect();
        }
    }

    private void SendMessageToServer(string messageType, object payload)
    {
        if (!isConnected || writer == null) return;

        try
        {
            NetworkMessage msg = new NetworkMessage
            {
                type = messageType,
                payload = JsonUtility.ToJson(payload)
            };
            string json = JsonUtility.ToJson(msg);
            writer.WriteLine(json);
        }
        catch (Exception e)
        {
            Debug.LogError($"送信エラー: {e.Message}");
        }
    }

    private void SendJoinRequest()
    {
        SendMessageToServer("Join", new JoinPayload { playerName = "UnityPlayer" });
    }

    public void SendMoveRequest(int fromX, int fromY, int toX, int toY, bool promote)
    {
        SendMessageToServer("MoveRequest", new MoveRequestPayload { fromX = fromX, fromY = fromY, toX = toX, toY = toY, promote = promote });
    }

    public void SendDropRequest(PieceType pieceType, int toX, int toY)
    {
        SendMessageToServer("DropRequest", new DropRequestPayload { pieceType = (int)pieceType, toX = toX, toY = toY });
    }

    public void SendUseSkillRequest()
    {
        SendMessageToServer("UseSkillRequest", new UseSkillRequestPayload { });
    }

    private void ProcessMessage(string jsonMessage)
    {
        try
        {
            NetworkMessage msg = JsonUtility.FromJson<NetworkMessage>(jsonMessage);
            switch (msg.type)
            {
                case "RoomInfo":
                    RoomInfoPayload roomInfo = JsonUtility.FromJson<RoomInfoPayload>(msg.payload);
                    MyPlayerType = (PlayerType)roomInfo.assignedPlayerType;
                    Debug.Log($"マッチング成功! あなたは: {MyPlayerType}");
                    break;

                case "GameEvent":
                    GameEventPayload gameEvent = JsonUtility.FromJson<GameEventPayload>(msg.payload);
                    HandleServerGameEvent(gameEvent);
                    break;

                case "GameOver":
                    GameOverPayload gameOver = JsonUtility.FromJson<GameOverPayload>(msg.payload);
                    HandleServerGameOver(gameOver);
                    break;
                
                case "Error":
                    ErrorPayload error = JsonUtility.FromJson<ErrorPayload>(msg.payload);
                    Debug.LogWarning($"サーバーからのエラー: {error.message}");
                    break;
            }
        }
        catch (Exception e)
        {
            Debug.LogError($"メッセージ処理エラー: {e.Message}");
        }
    }

    private void HandleServerGameEvent(GameEventPayload ev)
    {
        GameSystem gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameSystem == null) return;

        // サーバーからイベント（移動または打つ）を受けて盤面を同期
        if (ev.eventType == "Move")
        {
            gameSystem.OnServerMovePiece(ev.fromX, ev.fromY, ev.toX, ev.toY, (PlayerType)ev.activePlayer, ev.promote);
        }
        else if (ev.eventType == "Drop")
        {
            gameSystem.OnServerDropPiece((PieceType)ev.pieceType, ev.toX, ev.toY, (PlayerType)ev.activePlayer);
        }
        else if (ev.eventType == "Skill")
        {
            gameSystem.OnServerUseSkill((PlayerType)ev.activePlayer);
        }
    }

    private void HandleServerGameOver(GameOverPayload payload)
    {
        GameSystem gameSystem = FindAnyObjectByType<GameSystem>();
        if (gameSystem != null)
        {
            gameSystem.OnServerGameOver((PlayerType)payload.winner);
        }
    }

    public void Disconnect()
    {
        bool was = isConnected;
        isConnected = false;
        try
        {
            if (reader != null) reader.Close();
            if (writer != null) writer.Close();
            if (stream != null) stream.Close();
            if (socket != null) socket.Close();
        }
        catch (Exception e)
        {
            Debug.Log($"切断の後始末でエラー（無視します）: {e.Message}");
        }
        if (was) Debug.Log("切断しました。");
    }

    void OnApplicationQuit()
    {
        Disconnect();
    }
}

// ネットワークシリアライズ用クラス群
[System.Serializable]
public class NetworkMessage
{
    public string type;
    public string payload;
}

[System.Serializable]
public class JoinPayload
{
    public string playerName;
}

[System.Serializable]
public class RoomInfoPayload
{
    public int assignedPlayerType; // 0 = Player1, 1 = Player2
}

[System.Serializable]
public class MoveRequestPayload
{
    public int fromX;
    public int fromY;
    public int toX;
    public int toY;
    public bool promote;
}

[System.Serializable]
public class DropRequestPayload
{
    public int pieceType;
    public int toX;
    public int toY;
}

[System.Serializable]
public class UseSkillRequestPayload
{
}

[System.Serializable]
public class GameEventPayload
{
    public string eventType; // "Move" または "Drop"
    public int fromX;
    public int fromY;
    public int toX;
    public int toY;
    public int pieceType;
    public int activePlayer; // 0 = Player1, 1 = Player2
    public bool promote;
}

[System.Serializable]
public class GameOverPayload
{
    public int winner;
}

[System.Serializable]
public class ErrorPayload
{
    public string message;
}
