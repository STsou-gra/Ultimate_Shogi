# 真将棋盤戦（NEO SHOGI BOARD WARS）

盤面をひっくり返す、超自由な将棋ゲーム。<br>
駒を取ってポイントを貯め、ポイントを使ってスキルを発動する。新しい駒やギミックも追加予定。

- チーム：チーム28 ゲーム好き一般人
- 出展予定：ゲーム出展型イベント『大阪ゲームダンジョン2』（12/26）
- デモ動画：https://www.youtube.com/watch?v=fbzGp0XJGq8
- KC3Hack時のリポジトリ：https://github.com/kc3hack/2026_team28

<!-- TODO: ゲーム画面のスクリーンショットを1枚入れる -->

---

## 注力したポイント

### アイデア面
- 元の将棋のルールにひねりを加え、ソーシャルゲームのように遊べるゲーム性を目指した

### デザイン面
- 一目で操作方法が分かるようにした

### その他
- 手番のプレイヤー側にカメラが向くようにした

---

## 動作環境

| 項目 | バージョン |
|---|---|
| Unity | **6000.3.17f1**（全員このバージョンに揃えること） |
| レンダリング | URP（2D Renderer） |
| 入力 | Input System |
| サーバー（任意） | .NET 8 |

使用技術：Unity、Figma、DOTween

---

## セットアップ

```bash
# 1. Git LFS を有効にする（画像などは LFS で管理しています）
git lfs install

# 2. リポジトリを取得
git clone https://github.com/STsou-gra/Ultimate_Shogi.git
```

3. Unity Hub で「追加」→ クローンしたフォルダを選ぶ（Unity 6000.3.17f1 で開く）
4. `Assets/Scenes/GameTitle.unity` を開いて再生する

> 画像がピンク色や真っ白になる場合は、LFS の実体が取れていません。`git lfs pull` を実行してください。

---

## 遊び方

### 画面の流れ

```
GameTitle（タイトル）
  → OrganizationScene（スキル編成：各プレイヤーが5枠にスキルをセット）
  → Board（対局）
  → GameOver（結果）
```

はじめての人は、モード選択の「チュートリアル」から始めてください。本将棋型・合戦将棋型のどちらも、駒の動かし方から魔法スキル・錬成駒・勝ち方までを実際に操作しながら覚えられます。最後の自由練習では、エナジー 50 で、全部の魔法スキルと錬成駒を、編成の数に関係なく好きなだけ試せます。

自由練習では、相手（討伐任務のボス・将棋の駒・だれもいない）・難易度・フィールド・HP（無限にもできます）・駒の配置を「練習の設定」で選べます。練習の途中でも変えられます。

討伐任務をはじめて遊ぶ人は、ボス選択の右上の「はじめての方へ　チュートリアル」（T キー・パッドは X）から始めてください。合戦将棋型（赤鬼王など）と本将棋型（棋士）の動かし方を、それぞれ練習できます。

### 操作方法（キーボード）

| キー | 動作 |
|---|---|
| W A S D / 矢印キー | カーソル移動・選択肢の切り替え |
| F | 決定（駒を選ぶ・動かす・打つ） |
| Space | キャンセル |
| H | 持ち駒を選ぶ |
| マウスクリック | スキルボタン・UI操作 |

### 操作方法（ゲームパッド：Xbox のコントローラーなど）

キーボードと同時に使えます。最後に触ったのがパッドなら、画面のキーの案内もパッドのボタン名になります。

| ボタン | 動作 |
|---|---|
| 十字キー / 左スティック | カーソル移動・選択肢の切り替え（倒し続けると連続で動く） |
| A | 決定 |
| B | キャンセル・戻る |
| X | 持ち駒を選ぶ |
| Y | 必殺技（スキル編成画面ではスキルの詳細） |
| RB | 狙撃 |
| LB | 魔法の範囲の向き |
| View | 時間停止の解除 |
| RT ＋ A・B・X・Y・RB | 魔法 1〜5（編成の枠の順） |
| LT ＋ 十字キー → LT ＋ A | 錬成するレシピを選んで錬成 |
| Menu | ルール説明を開く・閉じる（合戦将棋型を一時停止しているときは再開） |
| LB / RB（スキル編成画面） | 戦闘型の切り替え |

- 合戦将棋型の2人対戦は、1つ目につないだパッドが先手、2つ目が後手です。CPU と対戦・討伐任務はどのパッドでも操作できます。
- 討伐任務で動かすのは王将だけです（十字キー・左スティックで直接動かす）。Y で錬成、X で魔法を選ぶ帯が王将の上に出ます。帯はコストの安い順で、開いたときはいちばん安いものが真ん中、LB で左・RB で右、A で決定、B で戻ります。盾・剣・翼・ワープ・ボムは王将だけにかかるので、対象の駒は選びません（ワープ・ボムは行き先だけ選ぶ）。選んでいるものの説明は右下（錬成）・左下（魔法）に出ます。キーボードでは H で錬成、E で魔法、A・D で選ぶ、F で決定です。
- 結果画面は、十字キーでボタンを選んで A で押します。
- 編成画面（Formation）の駒の配置はマウスで行います（パッドは A で次へ、B で戻る）。
- ブラウザ版は、ページを開いたあとパッドのボタンを一度押すと認識されます。

現在は1台の端末を2人で交代して遊ぶ対戦のみです。手番が替わるとカメラが回転します。

---

## フォルダ構成

```
Assets/
├─ Scenes/                 シーン
├─ Scripts/InGame/
│  ├─ GameSystem.cs        ターン進行・入力・成り・持ち駒・スキル使用の中心
│  ├─ GameBoard.cs         盤面データ・駒の配置/削除/入れ替え
│  ├─ Player.cs            持ち駒・スキルデッキ・ポイント
│  ├─ PointManager.cs      ポイントの保持と表示
│  ├─ GameCursor.cs        盤上のカーソル
│  ├─ GameController.cs    決定/キャンセル入力
│  ├─ GameCamera.cs        手番に応じたカメラ回転
│  ├─ HandUIManager.cs     持ち駒UI・メッセージ表示
│  ├─ DeckSelectController.cs  スキル編成画面
│  ├─ NetworkManager.cs    オンライン対戦用クライアント（開発中）
│  ├─ Piece/               駒（GamePiece を継承し CanMove で動きを定義）
│  ├─ Rules/               ルール判定（IGameRule：移動・打ち・二歩など）
│  └─ Skill/               スキルの仕組み（定義・効果・デッキ）
├─ SkillData/              スキルのデータ（ScriptableObject）
│  ├─ Database/            全スキルの一覧
│  ├─ Definition/          各スキルの名前・コスト・説明・アイコン
│  ├─ Effect/              各スキルの効果アセット
│  └─ Deck/                デッキ
├─ Prefabs/                駒・盤のマス・UIパーツ
├─ Image/                  画像素材
└─ Plugins/Demigiant/      DOTween

ShogiServer/               オンライン対戦用サーバー（.NET 8 / TCP 7777）
Ultimate-Shogi_WebBuild/   WebGL ビルド成果物
```

---

## スキルの仕組み

| 型 | 役割 |
|---|---|
| `SkillDefinition` | スキル1つ分のデータ（名前・アイコン・コスト・説明・効果） |
| `SkillEffect` | 効果の抽象クラス。`Execute(SkillContext)` を実装する |
| `SkillDeck` | プレイヤーのデッキ（最大5枠） |
| `SkillDatabase` | 編成画面に並ぶ全スキルの一覧 |
| `DeckTransferManager` | 編成画面 → 対局画面へデッキを受け渡す |

### スキルを追加する手順

1. `Assets/Scripts/InGame/Skill/SkillData/` に `SkillEffect` を継承したクラスを作る

   ```csharp
   [CreateAssetMenu(menuName = "UltimateShogi/Effects/My Skill")]
   public class MySkillEffect : SkillEffect
   {
     public override void Execute(SkillContext context)
     {
       // context.GameSystem / context.GameBoard / context.Player が使える
     }
   }
   ```

2. Project ウィンドウで右クリック → **Create > UltimateShogi > Effects > My Skill** → `SkillData/Effect/` に保存
3. **Create > UltimateShogi > Skill Definition** で定義を作り、名前・コスト・説明・アイコン・Effect を設定 → `SkillData/Definition/` に保存
4. `Resources/SkillDatabase.asset` の `All Skills` に追加する（ルール説明の魔法の一覧にも自動で出る）

---

## オンライン対戦サーバー（開発中）

```bash
cd ShogiServer
dotnet run
# → ポート 7777 で待ち受け
```

接続先は `NetworkManager` の `Server Address` / `Server Port` で変更します。<br>
現在 `NetworkManager` はどのシーンにも配置されていないため、ゲームはローカル対戦として動きます。

---

## 開発ルール

- `main` に直接 push しない。`feature/〇〇` ブランチを作り、Pull Request で取り込む
- **シーン（`.unity`）を編集するときはチームに一声かける**（同時編集すると統合がほぼ不可能なため）
- UIなどはできるだけプレハブに切り出し、シーンの直接編集を減らす
- コミットメッセージには「何をしたか」を書く（例：`スキル枠ボタンをGameSystemに接続`）
- Unity のバージョンを上げるときはチームで相談する

<!-- TODO: インデント（2スペース/4スペース）などのコーディング規約を決めて追記 -->

---

## 現状と今後の課題

- [ ] `OrganizationScene` をビルド設定に追加し、最初に開くシーンを `GameTitle` にする
- [ ] スキル枠ボタン5つを `GameSystem.OnSkillSlotClicked` に接続する
- [ ] 駒を取ったときにポイントを加算する（`GamePiece.piecePoint` は用意済み、加算処理は未実装）
- [ ] `GainCostEffect` のコスト回復処理を実装する
- [ ] 爆発・位置交換・王将複製で、対象のマスを選べるようにする
- [ ] 王将が2枚あるときの勝敗判定
- [ ] 使われていないクラス（`DeckBuildController`、`SelectionManager`、`GameSelectPanel`）を整理する
- [ ] 効果音・BGM、駒の移動やスキルの演出

<!-- TODO: GitHub Issues を使い始めたら、このリストは Issues へのリンクに置き換える -->

---

## ライセンス・使用素材

- ソースコード：MIT License（`LICENSE` を参照）<!-- TODO: 著作権者が「KC3-Management」のままでよいか確認 -->
- [DOTween](https://dotween.demigiant.com/)（Demigiant）：無料版。商用でも使え、ゲームの中の表記は不要（DOTween 自体を再配布するときは readme.txt と著作権の表示を付ける）
- [Dela Gothic One](https://github.com/syakuzen/DelaGothic)・[Noto Sans JP](https://fonts.google.com/noto/specimen/Noto+Sans+JP)・Liberation Sans（TextMesh Pro の標準）：SIL Open Font License 1.1
- [Material Symbols](https://fonts.google.com/icons)：Apache License 2.0（スキルアイコン）
- 駒の絵（討伐任務のボス・敵も）は自作（エディタのツール `Assets/Editor/PieceArt` で書き出す）

ビルドに入る素材のライセンスの表記は `Assets/Resources/Credits/ThirdPartyNotices.txt` にまとめてあり、タイトル画面の「クレジット」（パッドの Y・キーボードの C）で読めます。
ビルドのときには、同じ文章が `THIRD_PARTY_NOTICES.txt` としてビルドの横に置かれます。素材を足したら、この文章にも足してください。
<!-- TODO: 盤面・タイトルの飾りの画像の出典（自作か素材か）を追記 -->
