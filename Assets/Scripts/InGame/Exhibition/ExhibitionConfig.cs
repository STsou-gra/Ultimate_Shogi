using System.Collections.Generic;
using UnityEngine;

// 展示（試遊）の設定（アセットは Resources/Exhibition/ExhibitionConfig）。
//  ・offlineOnly：通信を一切使わない（NetworkManager は接続しない。オンライン対戦の分岐はすべてローカル対局になる）
//  ・presets / defaultPreset：おすすめの魔法スキル編成（編成画面の「おすすめ編成」・クイックスタート）
//  ・opponents / defaultOpponent：CPU の対戦相手（クイックスタートの相手。新しい CPU はアセットを足して opponents に入れる）
//  ・quickStart：タイトル画面に「▶ すぐに遊ぶ」を出す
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
    [Tooltip("クイックスタートの相手（空なら opponents の先頭）")]
    public CpuOpponentDef defaultOpponent;

    [Header("タイトル画面")]
    [Tooltip("タイトル画面に「▶ すぐに遊ぶ」（おすすめ編成で CPU とすぐ対局）を出す")]
    public bool quickStart = true;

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

    public LoadoutPreset PresetById(string id)
    {
        if (string.IsNullOrEmpty(id)) return null;
        foreach (LoadoutPreset p in Presets) if (p.Id == id) return p;
        return null;
    }
}
