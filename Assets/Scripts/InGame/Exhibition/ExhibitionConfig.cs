using System.Collections.Generic;
using UnityEngine;

// 展示（試遊）の設定（アセットは Resources/Exhibition/ExhibitionConfig）。
//  ・offlineOnly：通信を一切使わない（NetworkManager は接続しない。オンライン対戦の分岐はすべてローカル対局になる）
//  ・presets / defaultPreset：おすすめの魔法スキル編成（編成画面の「おすすめ編成」。編成を決めずに始めた対局も defaultPreset を使う）
//  ・opponents / defaultOpponent：CPU の対戦相手（新しい CPU はアセットを足して opponents に入れる）
//  ・quickStart：タイトル画面に「▶ すぐに遊ぶ」（討伐任務のはじめのボスにすぐ挑戦）を出す
//  ・raidOnly / raidBosses：討伐任務だけを遊べるようにする（タイトルは討伐任務のカードだけ、ボス選択は raidBosses のボスだけ。
//    ボスを選ぶと、おまかせ配置とボスごとの編成ですぐ対局する。ExhibitionSetup.StartRaid）
//  ・リセット：スタッフ用の強制リセット（F12・Esc の長押し・パッドの Select+Start の長押し。ExhibitionResetHotkey）
// アセットが見つからないときは、オフライン専用・プリセットなしの既定で動く（進行不能にしない）
[CreateAssetMenu(menuName = "UltimateShogi/Exhibition/Exhibition Config")]
public class ExhibitionConfig : ScriptableObject
{
    public const string ResourcePath = "Exhibition/ExhibitionConfig";

    [Header("通信")]
    [Tooltip("通信を一切使わない（展示ではオン）。オフにすると NetworkManager.ConnectToServer で接続できる")]
    public bool offlineOnly = true;

    [Header("おすすめ編成")]
    public List<LoadoutPreset> presets = new List<LoadoutPreset>();
    [Tooltip("初めて編成画面を開いたときに選んでおく編成（空なら presets の先頭）")]
    public LoadoutPreset defaultPreset;

    [Header("CPU の対戦相手")]
    public List<CpuOpponentDef> opponents = new List<CpuOpponentDef>();
    [Tooltip("既定の相手（空なら opponents の先頭）")]
    public CpuOpponentDef defaultOpponent;

    [Header("タイトル画面")]
    [Tooltip("タイトル画面に「▶ すぐに遊ぶ」（討伐任務のはじめのボスに、おまかせ編成ですぐ挑戦）を出す")]
    public bool quickStart = true;

    [Header("討伐任務だけ（展示）")]
    [Tooltip("討伐任務だけを遊べるようにする：タイトルは討伐任務のカードだけ（すぐに遊ぶ・通常対局・棋譜の再生は出さない）、" +
             "ボス選択は raidBosses のボスだけ。ボスを選ぶと駒の配置・魔法・錬成駒を自動で決めてすぐ対局する")]
    public bool raidOnly;
    [Tooltip("並べるボス（この順）と、ボスごとの魔法・錬成駒")]
    public List<ExhibitionRaidBoss> raidBosses = new List<ExhibitionRaidBoss>();

    [Header("棋士戦")]
    [Tooltip("棋士戦の NORMAL で、プレイヤーが錬成できるようにする（HARD・EX-HARD はいつも錬成できない）")]
    public bool kishiNormalForge = true;
    [Tooltip("棋士戦の NORMAL で錬成できる駒（錬成駒に選べる種類だけ。空なら火薬・狙撃手・鳥・巨人）")]
    public List<PieceType> kishiForgePicks = new List<PieceType>();

    [Header("スタッフ用の強制リセット")]
    public bool resetEnabled = true;
    [Tooltip("F12 ですぐタイトルへ戻す")]
    public bool resetWithF12 = true;
    [Tooltip("Esc（パッドは Select+Start）をこの秒数押し続けるとタイトルへ戻す。0 以下なら使わない")]
    public float resetHoldSeconds = 2f;

    static ExhibitionConfig cached;

    public static ExhibitionConfig Current
    {
        get
        {
            if (cached != null) return cached;
            cached = Resources.Load<ExhibitionConfig>(ResourcePath);
            if (cached == null)
            {
                Debug.LogWarning($"展示の設定（Resources/{ResourcePath}）が見つからないので、既定（オフライン専用・おすすめ編成なし）で動きます。");
                cached = CreateInstance<ExhibitionConfig>();
            }
            return cached;
        }
    }

    public static bool OfflineOnly => Current.offlineOnly;

    // 討伐任務だけか（並べられるボスが 1 体もなければ、今までどおりの画面にする）
    public static bool RaidOnly => Current.raidOnly && Current.RaidBosses.Count > 0;

    // 駒ごとの必殺技（突撃・貫通槍など）を使うか。どのモードでも使わない（GameSystem.SpecialMoveOf。ルール説明にも出さない）：
    // 展示の討伐任務でなくしてから、必殺技のキー（E・パッドの X）は魔法のリングに使っている。版 20 までの棋譜の再生では、記録どおりに使える
    public static bool PieceSpecials => false;

    // 並べるボス（ボスの定義があって選べるものだけ。同じボスは最初の 1 行だけ）
    public List<ExhibitionRaidBoss> RaidBosses
    {
        get
        {
            List<ExhibitionRaidBoss> list = new List<ExhibitionRaidBoss>();
            foreach (ExhibitionRaidBoss b in raidBosses)
            {
                if (b == null || b.Def == null || !b.Def.Implemented) continue;
                if (list.Exists(x => x.bossId == b.bossId)) continue;
                list.Add(b);
            }
            return list;
        }
    }

    // 棋士戦の NORMAL で錬成できる駒（設定が空なら、棋士の読まないオリジナル駒：火薬・狙撃手・鳥・巨人）
    public List<PieceType> KishiForgePicks
    {
        get
        {
            if (kishiForgePicks != null && kishiForgePicks.Count > 0) return kishiForgePicks;
            return new List<PieceType> { PieceType.Gunpowder, PieceType.Sniper, PieceType.Bird, PieceType.Giant };
        }
    }

    public ExhibitionRaidBoss RaidBoss(string bossId)
    {
        if (string.IsNullOrEmpty(bossId)) return null;
        return RaidBosses.Find(b => b.bossId == bossId);
    }

    public LoadoutPreset DefaultPreset
    {
        get
        {
            if (defaultPreset != null) return defaultPreset;
            foreach (LoadoutPreset p in presets) if (p != null) return p;
            return null;
        }
    }

    public CpuOpponentDef DefaultOpponent
    {
        get
        {
            if (defaultOpponent != null) return defaultOpponent;
            foreach (CpuOpponentDef o in opponents) if (o != null) return o;
            return null;
        }
    }

    // 編成画面に並べるおすすめ（null と重複を除く）
    public List<LoadoutPreset> Presets
    {
        get
        {
            List<LoadoutPreset> list = new List<LoadoutPreset>();
            foreach (LoadoutPreset p in presets) if (p != null && !list.Contains(p)) list.Add(p);
            if (defaultPreset != null && !list.Contains(defaultPreset)) list.Insert(0, defaultPreset);
            return list;
        }
    }

    // CPU 対戦の設定の画面（CpuSetupView）に並べる相手（null と重複を除く。defaultOpponent が一覧になければ先頭に入れる）
    public List<CpuOpponentDef> Opponents
    {
        get
        {
            List<CpuOpponentDef> list = new List<CpuOpponentDef>();
            foreach (CpuOpponentDef o in opponents) if (o != null && !list.Contains(o)) list.Add(o);
            if (defaultOpponent != null && !list.Contains(defaultOpponent)) list.Insert(0, defaultOpponent);
            return list;
        }
    }

    public CpuOpponentDef OpponentById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        if (defaultOpponent != null && defaultOpponent.Id == id) return defaultOpponent;
        foreach (CpuOpponentDef o in opponents) if (o != null && o.Id == id) return o;
        return null;
    }
}
