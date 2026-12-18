using UnityEngine;
using TMPro; // TextMeshProを使うために必要
using DG.Tweening; // DOTweenを使うために追加

// エナジーの表示（値は MatchState の EnergyState が持ち、Player.BindEnergy で CurrentPoint に反映される）
public class PointManager : MonoBehaviour
{
    [SerializeField] private TextMeshProUGUI scoreText; // インスペクターからTextを紐付け
    [SerializeField] private string label = "エナジー"; // 表示の見出し
    private int _currentPoint = 0;

    // ポイントを変更するためのプロパティ
   public int CurrentPoint
    {
        get => _currentPoint;
        set 
        { 
            _currentPoint = value;
            UpdateDisplay();// 値が変わった時に呼び出される
            AnimateScore(); // 値が変わった時にアニメーションを実行
        }
    }

    void Start()
    {
        UpdateDisplay(); // 開始時に0を表示
    }

    // 表示を更新するメソッド
    private void UpdateDisplay()
    {
        if (scoreText != null)
        {
            scoreText.text = $"{label}: {_currentPoint}";
        }
    }

    // 外部からポイントを加算したい時に呼ぶメソッド
    public void AddPoint(int amount)
    {
        CurrentPoint += amount;
    }

    private Color _baseColor;
    private bool _baseColorSaved;

    private void AnimateScore()
    {
        // 表示用テキストが未設定の場合は演出をスキップ
        if (scoreText == null) return;

        // 続けて加算されても大きさと色が元に戻るよう、前の演出を止めてから始める
        if (!_baseColorSaved) { _baseColor = scoreText.color; _baseColorSaved = true; }
        scoreText.DOKill();
        scoreText.transform.DOKill();
        scoreText.transform.localScale = Vector3.one;

        // 1. 一瞬1.2倍に膨らんでから元のサイズ(1.0)に戻る「パンチ」演出
        // 2. 一瞬白く光らせてから、シーンで決めた色（黄色）に戻す
        // 勝敗が決まるとすぐ結果画面へ移り、演出の途中で表示が消えることがあるので、消えたら演出も止める（SetLink）
        scoreText.transform.DOPunchScale(new Vector3(0.2f, 0.2f, 0.2f), 0.3f).SetLink(scoreText.gameObject);
        scoreText.DOColor(Color.white, 0.1f).SetLink(scoreText.gameObject).OnComplete(() => {
            scoreText.DOColor(_baseColor, 0.2f).SetLink(scoreText.gameObject);
        });
    }
}