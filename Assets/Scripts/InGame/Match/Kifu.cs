using System.Collections.Generic;
using UnityEngine;

// 棋譜（Prototype の src/game/kifu.js）：版・対局の設定・両者の魔法スキルの編成・乱数のシード・行動（MatchAction）の列。
// 各行動には、その行動の処理がすべて終わった時点の盤面のハッシュ（hash。MatchHash。GameSystem.StateHash）を添える。
// 棋譜の再生で盤面がずれたら、何手目でずれたか分かる。JsonUtility でそのまま JSON にする：
//
//  {
//    "format": "ultimate-shogi-unity-kifu", "version": 2, "createdAt": "2026-11-12T12:34:56Z", "app": "0.1",
//    "seed": 123456789,
//    "config": { "mode": "versus", "ruleset": "honshogi", "boss": "", "firstPlayer": 0 },   … 討伐任務は mode "bossRaid"・ruleset "kassen"・boss "akaoni"
//    "setup": { "pieces": [{ "type": 7, "x": 0, "y": 4 }, ...], "forgePicks": [9, 12] },   … 討伐任務の編成（基本対戦は空。版 2 から）
//    "loadouts": [{ "skills": ["Shield", "Sword", "Pitfall", "Meteor", "TimeStop"] }, { ... }],   … 枠の順（空き枠は ""）
//    "endTick": -1,                                                  … 合戦将棋型：保存した時点の tick（本将棋型は -1）
//    "actions": [{ "type": 0, "owner": 0, "t": -1, "from": { "x": 2, "y": 6 }, "to": { "x": 3, "y": 6 }, ..., "hash": "1a2b3c4d" }, ...]
//  }
//
// 合戦将棋型（config.ruleset = "kassen"）の行動には、行動したプレイヤー owner と、行動を実行した tick の t が付く（Prototype の棋譜の版 2 と同じ）。
// 再生は同じシードで始めた対局の両方の席に RealtimeReplayController を付け、記録した tick に記録した順で入れる（GameSystem.Kifu.cs）。
//
// Prototype の棋譜（format "ultimate-shogi-kifu"）とは互換性がない：座標の x と y が逆（MatchAction の説明）・
// 魔法の Id（SkillDefinition.Id。"Shield" など）・行動の type が数値・ハッシュに入れる項目が違うため、別の format 名にしている。
// MonoBehaviour に依存しない（再生・保存は GameSystem.Kifu.cs、ファイルの選択は KifuFileDialog）
[System.Serializable]
public class KifuConfig
{
    // モード（GameModeDef.Id：基本対戦 versus・討伐任務 bossRaid）× 戦闘型（BattleRuleset.Id：本将棋型 honshogi・合戦将棋型 kassen）。Prototype の config
    public string mode = "versus";
    public string ruleset = "honshogi";
    // 討伐任務：ボス（BossDef.Id。基本対戦は ""。版 2 から）
    public string boss = "";

    public BattleRuleset Ruleset => BattleRulesets.ById(ruleset);
    public int firstPlayer = (int)MatchConfig.FirstPlayer;
}

// 1 人分の魔法スキルの編成（枠の順。SkillDefinition.Id、空き枠は ""）
[System.Serializable]
public class KifuLoadout
{
    public List<string> skills = new List<string>();
    // 通常対局の錬成駒（SkillDeck.forgePicks。版 22 から。hasForgePicks が false なら全部の種類）
    public bool hasForgePicks;
    public List<PieceType> forgePicks = new List<PieceType>();

    public static KifuLoadout From(SkillDeck deck)
    {
        KifuLoadout l = new KifuLoadout();
        if (deck == null || deck.skills == null) return l;
        l.hasForgePicks = deck.hasForgePicks;
        if (deck.hasForgePicks) l.forgePicks.AddRange(deck.forgePicks);
        foreach (SkillDefinition s in deck.skills) l.skills.Add(s != null ? s.Id : "");
        return l;
    }

    public KifuLoadout Clone()
    {
        return new KifuLoadout
        {
            skills = new List<string>(skills ?? new List<string>()),
            hasForgePicks = hasForgePicks,
            forgePicks = new List<PieceType>(forgePicks ?? new List<PieceType>()),
        };
    }
}

// 棋譜の 1 行動（MatchAction の項目。hash（MatchAction にある）には、その行動の処理がすべて終わった時点の盤面のハッシュ
// （16 進 8 桁。まだ終わっていなければ ""）を入れる）
[System.Serializable]
public class KifuEntry : MatchAction
{
    public static KifuEntry From(MatchAction a)
    {
        KifuEntry e = new KifuEntry
        {
            type = a.type,
            owner = a.owner,
            t = a.t,
            from = a.from,
            to = a.to,
            promote = a.promote,
            piece = a.piece,
            skill = a.skill ?? "",
            targets = a.targets != null ? new List<MatchSquare>(a.targets) : new List<MatchSquare>(),
            orient = a.orient,
        };
        return e;
    }

    // 合戦将棋型の再生（RealtimeReplayController）に渡す記録（owner・t・hash つき）
    public MatchAction ToRecorded()
    {
        MatchAction a = ToAction();
        a.hash = hash ?? "";
        return a;
    }

    // 再生に渡す行動（hash を除く。Prototype の actionOf）
    public MatchAction ToAction()
    {
        return new MatchAction
        {
            type = type,
            owner = owner,
            t = t,
            from = from,
            to = to,
            promote = promote,
            piece = piece,
            skill = skill ?? "",
            targets = targets != null ? new List<MatchSquare>(targets) : new List<MatchSquare>(),
            orient = orient,
        };
    }
}

[System.Serializable]
public class KifuFile
{
    public const string Format = "ultimate-shogi-unity-kifu";
    // 版 2：討伐任務（config.boss と setup）を足した。版 1（基本対戦だけ）も読める。
    // 版 3：合戦将棋型の隕石が、着弾してから炎上するようになった（形式は同じ）。版 2 までの棋譜は、発動した時点で炎上する決まりで再生する
    // 版 4：合戦将棋型の隕石が、着弾してから駒・ボスに当たるようになった（形式は同じ）。版 3 までの棋譜は、発動した時点で当たる決まりで再生する
    // 版 5：エナジーに上限（MatchConfig.EnergyMax）が付いた（形式は同じ）。版 4 までの棋譜は、上限なしで再生する
    // 版 6：棋士戦のプレイヤーが駒を取ったときのエナジーが、駒の価値の全額になり、討伐任務の手下を倒すとエナジーを得るようになった（形式は同じ）。
    //       版 5 までの棋譜は、半分・手下はなしのまま再生する
    // 版 7：討伐任務で、駒の移動・必殺技ごとの +2 エナジーがなくなった（形式は同じ）。版 6 までの棋譜は、+2 ありで再生する
    // 版 8：魔法「壁」が、敵味方問わず 5 回の攻撃で壊れるようになった（形式は同じ）。版 7 までの棋譜は、攻撃では壊れない壁のまま再生する
    // 版 9：飛竜の突進が、行き先だけでなく通り道のマスすべてに当たるようになった（形式は同じ）。版 8 までの棋譜は、行き先の 3×3 だけのまま再生する
    // 版 10：飛竜の空のマスが炎上しなくなり、範囲がすべて空の隕石は激突せずに落ちていく（ボスに 2 倍のダメージと気絶）ようになった（形式は同じ）。
    //        版 9 までの棋譜は、空も地上と同じ決まりのまま再生する
    // 版 11：討伐任務のボスの攻撃の予告が短くなり、難易度の差が大きくなった（形式は同じ）。版 10 までの棋譜は、今までの長さのまま再生する
    // 版 12：討伐任務のボスの突進・進撃・暴れ回り・炎の息・薙ぎ払いが、プレイヤーの駒のいるところを狙いやすくなった（形式は同じ）。
    //        版 11 までの棋譜は、駒を見ずに選ぶまま再生する
    // 版 13：討伐任務（合戦将棋型）で、対局開始の演出の間も王将を動かせるようになった（tick 0 の移動に連打の間隔が付かない。形式は同じ）。
    //        版 12 までの棋譜は、間隔が付くまま再生する
    // 版 14：合戦将棋型のボム・剣・弓矢・破壊砲・狙撃・ブラックホールと、駒が火薬のマスに着いた爆発のボスへのダメージが、
    //        演出の爆発・着弾と同時に当たるようになった（形式は同じ）。版 13 までの棋譜は、発動した時点で当たるまま再生する
    // 版 15：月面要塞（要塞の EX-HARD）が、守護プログラムとビットの新しい 5 階層になった（形式は同じ）。
    //        版 14 までの棋譜は、ほかの要塞と同じ 5 階層のまま再生する（BossDefs.ForKifu）
    // 版 16：討伐任務の王将が炎上マスに入っても消失せず、HP が 1 減るようになった。月面要塞の番人の旋回突撃が、踏んだ駒に 1 歩で 2 回当たらなくなった
    //        （形式は同じ）。版 15 までの棋譜は、王将も消失し、旋回突撃が 2 回当たるまま再生する
    // 版 17：討伐任務の敵の巨人型の駒（守護プログラム・幻影のボスの駒）が、攻撃力が決まっている魔法で攻撃力の半分の HP を減らすようになった（形式は同じ）。
    //        版 16 までの棋譜は、何で攻撃しても HP が 1 減るまま再生する
    // 版 18：天空要塞（要塞の HARD）が、天使駒・巨天使・番人・天空王の新しい 5 階層になった（形式は同じ）。
    //        版 17 までの棋譜は、要塞と同じ 5 階層のまま再生する（BossDefs.ForKifu）
    // 版 19：黄鬼王・黒鬼王と、大将軍の HARD・EX-HARD の HP が 200・300 になった（形式は同じ）。
    //        版 18 までの棋譜は、HP 100 のまま再生する（BossDefs.ForKifu）
    // 版 20：天空要塞の第 3 階層が、「王」の字の床と巨天使 4 体になった（形式は同じ）。
    //        版 19 までの棋譜は、「工」の字の床と巨天使 1 体のまま再生する
    // 版 21：基本対戦（versus）が、討伐任務と同じ決まり（超常魔法は最初から・使える魔法・魔法は王将だけ・錬成できる駒・錬成した駒は自分で置く）になった
    //        （形式は同じ）。版 20 までの基本対戦の棋譜は、以前の決まり（GameModes.VersusOld）のまま再生する
    // 版 22：錬成駒を 8 種まで自由に選ぶようになった（討伐任務は setup.freeForge。通常対局は loadouts の forgePicks）。魔法の枠も 8 つになった。
    //        版 21 までの棋譜は、初期配置の駒は自動で錬成でき、通常対局は全部の種類を錬成できるまま再生する
    // 版 23：討伐任務の王将が自分から火薬のマスに入ると、HP が 1 減るようになった（形式は同じ）。版 22 までの棋譜は、減らないまま再生する
    // 版 24：無敵の駒の攻撃のダメージが 2 倍、無敵の王将の攻撃の間隔が半分になった（形式は同じ）。版 23 までの棋譜は、強くならないまま再生する
    public const int Version = 24;
    public const int OldestVersion = 1;

    public string format = Format;
    public int version = Version;
    public string createdAt = "";   // 保存した対局を始めた時刻（UTC・ISO 8601。ファイル名にも使う）
    public string app = "";         // 記録したゲームの版（Application.version。参考）
    public uint seed;               // 対局の乱数のシード（MatchState.Rng）
    public KifuConfig config = new KifuConfig();
    public List<KifuLoadout> loadouts = new List<KifuLoadout>();   // [先手, 後手]（討伐任務の後手はボスの席なので空）
    // 討伐任務の編成（Prototype の棋譜の setup：自陣に並べた駒と、錬成駒の編成。基本対戦は空）
    public RaidFormation setup = new RaidFormation();
    // デバッグキー（CellDebugTool）でマスを変えた対局（再生しても同じ盤面にならない）
    public bool debugEdited;
    // 合戦将棋型：保存した時点の tick（Prototype の endTick。本将棋型は -1）
    public int endTick = -1;
    public List<KifuEntry> actions = new List<KifuEntry>();

    // 新しい対局の棋譜（行動はまだない。Prototype の createKifu）
    public static KifuFile Create(uint seed, SkillDeck deck1, SkillDeck deck2, BattleRuleset ruleset = null,
                                  GameModeDef mode = null, string bossId = null, RaidFormation formation = null)
    {
        return new KifuFile
        {
            config = new KifuConfig { mode = (mode == null || mode == GameModes.VersusOld ? GameModes.Versus : mode).Id, ruleset = (ruleset ?? BattleRulesets.Honshogi).Id, boss = bossId ?? "" },
            setup = formation != null ? formation.Clone() : new RaidFormation(),
            createdAt = System.DateTime.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture),
            app = Application.version,
            seed = seed,
            loadouts = new List<KifuLoadout> { KifuLoadout.From(deck1), KifuLoadout.From(deck2) },
        };
    }

    public int Count => actions != null ? actions.Count : 0;

    // 合戦将棋型の隕石が、発動した時点で炎上する決まりの棋譜か（版 2 まで。MatchPolicy.IgnitesImmediately）
    public bool IgnitesImmediately => version < 3;
    // 合戦将棋型の隕石が、発動した時点で駒・ボスに当たる決まりの棋譜か（版 3 まで。MatchPolicy.MeteorHitsImmediately）
    public bool MeteorHitsImmediately => version < 4;
    // エナジーに上限がない決まりの棋譜か（版 4 まで）
    public bool EnergyUncapped => version < 5;
    // 棋士戦でも取った側のエナジーが駒の価値の半分で、手下はエナジーなしの決まりの棋譜か（版 5 まで。MatchPolicy.OldCaptureEnergy）
    public bool OldCaptureEnergy => version < 6;
    // 盤上の駒の移動・必殺技ごとに得るエナジー（版 6 までの討伐任務の棋譜だけ +2。MatchPolicy.MoveEnergy）
    public int MoveEnergy => version < 7 && config != null && config.mode == GameModes.BossRaid.Id ? RaidRules.OldMoveEnergy : 0;

    // 魔法「壁」が攻撃では壊れない決まりの棋譜か（版 7 まで。MatchPolicy.UnbreakableWalls）
    public bool UnbreakableWalls => version < 8;
    // 飛竜の突進が行き先の 3×3 だけに当たる決まりの棋譜か（版 8 まで。MatchPolicy.DashHitsLandingOnly）
    public bool DashHitsLandingOnly => version < 9;
    // 飛竜の空のマスも炎上し、隕石が激突する決まりの棋譜か（版 9 まで。MatchPolicy.SkyActsAsGround）
    public bool SkyActsAsGround => version < 10;
    // ボスの攻撃の予告が、短くする前の長さの決まりの棋譜か（版 10 まで。MatchPolicy.OldBossTelegraph）
    public bool OldBossTelegraph => version < 11;
    // ボスの攻撃の行き先・範囲を、駒を見ずに選ぶ決まりの棋譜か（版 11 まで。MatchPolicy.OldBossAim）
    public bool OldBossAim => version < 12;
    // 対局開始の演出の間は王将も動かせず、tick 0 の移動にも連打の間隔が付く決まりの棋譜か（版 12 まで。MatchPolicy.NoOpeningMoves）
    public bool NoOpeningMoves => version < 13;
    // 合戦将棋型の魔法・狙撃が、発動した時点で当たる決まりの棋譜か（版 13 まで。MatchPolicy.StrikesHitImmediately）
    public bool StrikesHitImmediately => version < 14;
    // 討伐任務の王将も、炎上マスに入ると消失する決まりの棋譜か（版 15 まで。MatchPolicy.KingBurnsAway）
    public bool KingBurnsAway => version < 16;
    // 番人の旋回突撃が、踏んだ駒に同じ 1 歩で 2 回当たる決まりの棋譜か（版 15 まで。MatchPolicy.OldMoonSpin）
    public bool OldMoonSpin => version < 16;
    // 討伐任務の敵の巨人型の駒が、魔法でも HP 1 しか減らない決まりの棋譜か（版 16 まで。MatchPolicy.OldGiantDamage）
    public bool OldGiantDamage => version < 17;
    // 天空要塞の第 3 階層が、「工」の字の床と巨天使 1 体の決まりの棋譜か（版 19 まで。MatchPolicy.OldSkyFloor3）
    public bool OldSkyFloor3 => version < 20;
    // 基本対戦が、討伐任務にそろえる前の決まりの棋譜か（版 20 まで。GameModes.VersusOld）
    public bool OldVersus => version < 21;
    // 討伐任務の王将が、火薬のマスに入っても HP が減らない決まりの棋譜か（版 22 まで。MatchPolicy.KingBlastproof）
    public bool KingBlastproof => version < 23;
    // 無敵の駒の攻撃が強くならない決まりの棋譜か（版 23 まで。MatchPolicy.OldInvincible）
    public bool OldInvincible => version < 24;
    // この棋譜のボスの定義（討伐任務・棋士戦でなければ null）
    public BossDef BossDefinition => config != null ? BossDefs.ForKifu(config.boss, version) : null;

    public string ToJson()
    {
        return JsonUtility.ToJson(this, true) + "\n";
    }

    // JSON 文字列を棋譜として読む（Prototype の parseKifu）。形式が違えば理由つきの KifuFormatException
    public static KifuFile Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) throw new KifuFormatException("ファイルが空です");
        // 形式の確認だけを先に読む（JsonUtility は知らない項目を無視するので、ほかの JSON も読めてしまう）
        KifuHeader header = KifuHeader.Read(text);
        if (header == null) throw new KifuFormatException("JSON として読めません");
        if (header.format == MatchSnapshot.Format) throw new KifuFormatException("局面のファイルです（「局面を読み込む」で開いてください）");
        if (header.format == "ultimate-shogi-kifu") throw new KifuFormatException("Prototype（Web 版）の棋譜は Unity 版では再生できません（座標・魔法の名前が違うため）");
        if (header.format != Format) throw new KifuFormatException("この対局の棋譜ファイルではありません");
        if (header.version < OldestVersion || header.version > Version) throw new KifuFormatException($"対応していない棋譜の版です（version {header.version}）");

        KifuFile k;
        try
        {
            k = JsonUtility.FromJson<KifuFile>(text);
        }
        catch (System.ArgumentException)
        {
            throw new KifuFormatException("JSON として読めません");
        }
        if (k == null || k.loadouts == null || k.loadouts.Count != 2 || k.actions == null)
        {
            throw new KifuFormatException("棋譜の中身が壊れています");
        }
        if (k.config == null) k.config = new KifuConfig();
        if (string.IsNullOrEmpty(k.config.ruleset)) k.config.ruleset = BattleRulesets.Honshogi.Id;
        if (string.IsNullOrEmpty(k.config.mode)) k.config.mode = GameModes.Versus.Id;
        if (k.config.boss == null) k.config.boss = "";
        if (k.setup == null) k.setup = new RaidFormation();
        if (k.setup.pieces == null) k.setup.pieces = new List<RaidPlacement>();
        if (k.setup.forgePicks == null) k.setup.forgePicks = new List<PieceType>();
        if (GameModes.ById(k.config.mode) == null || k.config.Ruleset == null)
        {
            throw new KifuFormatException($"Unity 版にはまだない対局の設定です（{k.config.mode} × {k.config.ruleset}）");
        }
        if (k.config.mode == GameModes.BossRaid.Id)
        {
            // 討伐任務：ボスと編成が要る（ボスの戦闘型・編成の決まりに合わないものは再生できない）
            BossDef boss = k.BossDefinition;
            if (boss == null || !boss.Implemented) throw new KifuFormatException($"Unity 版にはまだないボスの棋譜です（{k.config.boss}）");
            if (k.config.ruleset != boss.RulesetId) throw new KifuFormatException($"討伐任務の棋譜の戦闘型が違います（{k.config.ruleset}）");
            List<string> errors = RaidRules.Validate(k.setup, boss, out _);
            if (errors.Count > 0) throw new KifuFormatException("討伐任務の棋譜の編成が正しくありません（" + errors[0] + "）");
        }
        if (GameModes.IsShogiRaidId(k.config.mode))
        {
            // 棋士戦：本将棋型のボス（編成は王将 1 枚と、NORMAL で錬成するときの錬成駒。難易度はモードの Id）
            BossDef boss = BossDefs.ById(k.config.boss);
            if (boss == null || !boss.Implemented || !boss.IsShogiBoss) throw new KifuFormatException($"Unity 版にはまだないボスの棋譜です（{k.config.boss}）");
            if (k.config.ruleset != boss.RulesetId) throw new KifuFormatException($"棋士戦の棋譜の戦闘型が違います（{k.config.ruleset}）");
        }
        foreach (KifuLoadout l in k.loadouts)
        {
            if (l.skills == null) l.skills = new List<string>();
            if (l.forgePicks == null) l.forgePicks = new List<PieceType>();
        }
        foreach (KifuEntry e in k.actions)
        {
            if (e == null) throw new KifuFormatException("棋譜の中身が壊れています");
            if (e.targets == null) e.targets = new List<MatchSquare>();
            if (e.skill == null) e.skill = "";
            if (e.hash == null) e.hash = "";
            // 合戦将棋型は、どの行動にも行動したプレイヤーと tick がある
            if (k.config.Ruleset.Realtime && (!e.Owner.HasValue || e.t < 0)) throw new KifuFormatException("合戦将棋型の棋譜の行動に、行動したプレイヤー（owner）か時刻（t）がありません");
        }
        return k;
    }

    // 保存するファイル名（Prototype の downloadKifu と同じ ultimate-shogi-日時.json。日時は createdAt（UTC））
    public string FileName => $"ultimate-shogi-{Stamp(createdAt)}.json";

    // "2026-11-12T12:34:56Z" → "20261112-123456"（読めなければ今の時刻）
    public static string Stamp(string iso)
    {
        System.DateTime t;
        if (!System.DateTime.TryParse(iso, System.Globalization.CultureInfo.InvariantCulture,
                System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal, out t))
        {
            t = System.DateTime.UtcNow;
        }
        return t.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
    }
}

// 棋譜・局面のファイルの形式の確認用（format と version だけ読む）
[System.Serializable]
public class KifuHeader
{
    public string format = "";
    public int version;

    public static KifuHeader Read(string text)
    {
        try
        {
            return JsonUtility.FromJson<KifuHeader>(text);
        }
        catch (System.ArgumentException)
        {
            return null;
        }
    }
}

// 棋譜・局面のファイルが読めない（理由は Message。画面にそのまま出す）
public class KifuFormatException : System.Exception
{
    public KifuFormatException(string message) : base(message) { }
}
