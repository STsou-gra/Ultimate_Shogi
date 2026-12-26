// 説明用紙（A4 × 3）の HTML を作る。 node build.js → index.html
const fs=require('fs'),path=require('path');
const K=(t,c='')=>`<span class="key ${c||(/^[ABXY]$/.test(t)?t:'')}">${t}</span>`;
let rays='';for(let i=0;i<36;i+=1){const a=i*10*Math.PI/180,b=(i*10+5)*Math.PI/180,R=420;rays+=`<path d="M105 120L${(105+R*Math.cos(a)).toFixed(1)} ${(120+R*Math.sin(a)).toFixed(1)}L${(105+R*Math.cos(b)).toFixed(1)} ${(120+R*Math.sin(b)).toFixed(1)}Z"/>`}
const bg=`<svg class="rays" viewBox="0 0 210 297" fill="#1c1c26">${rays}</svg>`;
const head=(n,en,t)=>`<header><div class="tag">NEO SHOGI BOARD WARS</div><div class="logo">真将棋盤戦</div><div class="card"><i></i></div><div class="ct"><div class="no">${n}</div><div><small>${en}</small><h1>${t}</h1></div></div></header>`;
const foot=(n,t)=>`<footer><span>${t}</span><span class="d">${n} / 3</span></footer>`;
const cost=n=>`<span class="cost">${n}<small>エナジー</small></span>`;

// コントローラーの図（Xbox の配置）
const lab=(x,y,t,s,anchor='middle')=>`<text x="${x}" y="${y}" text-anchor="${anchor}" font-family="Dela" font-size="4.6" fill="#ffd400">${t}</text><text x="${x}" y="${y+4.4}" text-anchor="${anchor}" font-family="Noto" font-weight="700" font-size="3.5" fill="#fff">${s}</text>`;
const btn=(x,y,t,c,f)=>`<circle cx="${x}" cy="${y}" r="4.1" fill="${c}" stroke="#000" stroke-width=".5"/><text x="${x}" y="${y+1.9}" text-anchor="middle" font-family="Dela" font-size="5" fill="${f}">${t}</text>`;
const line=(...p)=>`<polyline points="${p.join(' ')}" fill="none" stroke="#ffd400" stroke-width=".55"/>`;
const pad=`<svg class="pad" viewBox="0 5 120 106">
<rect x="27" y="28" width="22" height="9" rx="3" fill="#cfd3dd"/><rect x="71" y="28" width="22" height="9" rx="3" fill="#cfd3dd"/>
<text x="38" y="33.8" text-anchor="middle" font-family="Dela" font-size="4" fill="#000">LB</text><text x="82" y="33.8" text-anchor="middle" font-family="Dela" font-size="4" fill="#000">RB</text>
<path d="M32 35H88C98 35 103 43 106 57C109 71 109 84 102 86C95 88 90 74 82 72H38C30 74 25 88 18 86C11 84 11 71 14 57C17 43 22 35 32 35Z" fill="#3a3d49" stroke="#fff" stroke-width="1"/>
<circle cx="34" cy="49" r="6.6" fill="#15151c" stroke="#ffd400" stroke-width=".9"/><circle cx="34" cy="49" r="3.6" fill="#555a69"/>
<path d="M44 58h4.6v4.2h4.2v4.6h-4.2v4.2H44v-4.2h-4.2v-4.6H44Z" fill="#15151c" stroke="#ffd400" stroke-width=".9"/>
<circle cx="72" cy="64" r="5.6" fill="#15151c" stroke="#777" stroke-width=".6"/>
<circle cx="54" cy="49" r="2" fill="#cfd3dd"/><circle cx="66" cy="49" r="2" fill="#cfd3dd"/>
${btn(87,42.6,'Y','#ffcf2e','#000')}${btn(79.4,50,'X','#3f87ea','#fff')}${btn(94.6,50,'B','#ec4a45','#fff')}${btn(87,57.4,'A','#57b947','#000')}
${line('34,55.6','34,60','8,78','8,91')}${line('46.3,71','46.3,82','22,91')}${lab(1,97,'スティック・十字キー','王将を動かす・選ぶ','start')}
${line('87,61.5','87,80','82,91')}${lab(84,97,'A','決定／押しながらで攻撃')}
${line('98.7,50','113,50','113,28')}${lab(110,20,'B','戻る')}
${line('87,38.5','96,24')}${lab(95,15.5,'Y','錬成')}
${line('79.4,45.9','74,24')}${lab(75,15.5,'X','魔法')}
${line('38,28','38,18')}${lab(34,9.5,'LB・RB','メニューで左右に選ぶ')}
${line('54,47','54,42')}<text x="54" y="40.6" text-anchor="middle" font-family="Dela" font-size="3" fill="#ffd400">View</text>
${line('66,47','66,42')}<text x="66" y="40.6" text-anchor="middle" font-family="Dela" font-size="3" fill="#ffd400">Menu</text>
<text x="60" y="109.5" text-anchor="middle" font-family="Noto" font-weight="700" font-size="3.5" fill="#fff"><tspan fill="#ffd400">Menu</tspan> 一時停止　<tspan fill="#ffd400">View</tspan> 停止世界を早めに終わる</text>
</svg>`;

const p1=`<section class="page">${bg}${head(1,'HOW TO PLAY','遊び方と操作')}
<div class="goal"><div class="win"><span class="d">勝ち</span>ボスの HP を 0 にする</div><div class="lose"><span class="d">負け</span>王将の HP が 0 になる</div><div><span class="d y">動かすのは王将だけ</span>ほかの駒は、味方が自動で戦う</div></div>
<div class="panel"><h2>画面の見かた</h2><div class="screen"><div class="scr"><img class="shot" src="img/full.jpg">
<i class="n" style="left:20.9%;top:5%;font-style:normal">1</i><i class="n" style="left:20.9%;top:14.7%;font-style:normal">2</i><i class="n" style="left:20.9%;top:33%;font-style:normal">3</i><i class="n" style="left:56%;top:49%;font-style:normal">4</i><i class="n" style="left:54.5%;top:59.6%;font-style:normal">5</i><i class="n" style="left:78.9%;top:5%;font-style:normal">6</i><i class="n" style="left:78.9%;top:62.5%;font-style:normal">7</i></div>
<ul class="legend">
<li><i class="n" style="font-style:normal">1</i><div><b>ボスの HP</b>下に次の攻撃が出る</div></li>
<li><i class="n" style="font-style:normal">2</i><div><b>王将の HP</b>当たると 1 減る</div></li>
<li><i class="n" style="font-style:normal">3</i><div><b>魔法スキル</b>赤いものが今使える</div></li>
<li><i class="n" style="font-style:normal">4</i><div><b>あなた（王将）</b></div></li>
<li><i class="n" style="font-style:normal">5</i><div><b class="red">赤いマス</b>攻撃が来る。外へ逃げろ！</div></li>
<li><i class="n" style="font-style:normal">6</i><div><b>駒錬成</b>作れる駒の一覧</div></li>
<li><i class="n" style="font-style:normal">7</i><div><b>エナジー</b>魔法と錬成に使う。<br>1 秒に 1 たまる</div></li>
</ul></div></div>
<div class="ops"><div class="panel blue"><h2>操作</h2>${pad}
<div class="kb"><span class="y">キーボードなら</span><div class="kg"><i>移動・選ぶ</i><span class="w">${K('W')} ${K('A','k')} ${K('S')} ${K('D')}・矢印キー</span><i>攻撃</i><span>${K('F')} ＋方向</span><i>魔法</i><span>${K('E')}</span><i>錬成</i><span>${K('H')}</span><i>狙撃</i><span>${K('G')}<small class="only">棋士戦</small></span><i>戻る</i><span>${K('Space')}</span><i>決定</i><span>${K('F')}</span><i>停止世界</i><span>${K('Q')} で終了</span><i>一時停止</i><span>${K('Esc')}</span><i>対局の外</i><span class="w">決定 ${K('Enter')}　戻る ${K('Esc')}</span></div></div></div>
<div class="acts">
<div class="act"><h3>よける</h3><img class="shot" src="img/a_dodge.jpg"><p>スティックで<b class="red">赤いマスの外</b>へ。<br>斜めにも動ける</p></div>
<div class="act"><h3>攻撃する</h3><img class="shot" src="img/a_attack.jpg"><p>${K('A')} を<b>押しながら</b>敵の方へ。<br>よけたあとがチャンス！</p></div>
<div class="act"><h3>魔法を使う</h3><img class="shot" src="img/a_magic.jpg"><p>${K('X')} → ${K('LB')} ${K('RB')} で選び ${K('A')}<br>狙う魔法は、場所を選んで ${K('A')}</p></div>
<div class="act"><h3>駒を錬成する</h3><img class="shot" src="img/a_forge.jpg"><p>${K('Y')} → ${K('LB')} ${K('RB')} で選び ${K('A')}<br>光っているマスを選んで ${K('A')}</p></div>
</div></div>
<div class="note"><span class="d">棋士戦だけは別ルール</span>1 手ずつ指す将棋。くわしくは 3 枚目の「棋士」へ<span class="d n2">大将軍</span>兵も全滅させたら勝ち</div>
${foot(1,'<b>はじめ方</b>　'+K('A')+' で進み、ボスと難易度を選ぶ　　<b>練習</b>　ボス選択で '+K('X')+'（キーボードは '+K('T')+'）「チュートリアル」')}</section>`;

const M=[['盾','盾','',3,'王将への攻撃を 1 回防ぐ。炎上マスは防げない。棋士戦は、割れると 3 ターン張れない','m_shield'],['剣','剣','',4,'向きを決めて、となりの 3 マスを斬る。<b>5 ダメージ</b>','m_sword'],
['ボ','ボム','',4,'2 マス先の 3×3 を爆発させる。<b>4 ダメージ</b>','m_bomb'],['弓','弓矢','',5,'前か横の、はなれた敵を射抜く。<b>4 ダメージ</b>','m_bow'],
['翼','翼','',3,'炎や落とし穴、空の上も進めるようになる','m_wing'],['ワ','ワープ','',3,'空いたマスへ瞬間移動。棋士戦で敵陣へ飛ぶには、敵陣に自分の駒が必要','m_warp'],
['隕','隕石','u',10,'3×3 に落として炎上させる。<b>12 ダメージ</b>。炎に入ると、王将も HP が減る','m_meteor'],['破','破壊砲','u',18,'縦 3 列を奥まで消し飛ばす。<b>24 ダメージ</b>','m_cannon'],
['停','停止世界','s',30,'10 秒間、時間を止めて自分だけ動ける（棋士戦は 10 回まで）','m_time'],['ア','アンデッド・<br>パラダイス','s',30,'倒された味方の駒が、アンデッドになって戦う','m_undead']];
const rk={'':'通常',u:'必殺',s:'超常'};
const mg=m=>`<div class="mg ${m[2]}"><img src="img/${m[5]}.jpg"><div><div class="t"><span class="ic">${m[0]}</span><span class="nm"${m[1].includes('<br>')?' style="font-size:8.4pt;line-height:1.15"':''}>${m[1]}</span>${cost(m[3])}</div><p><span class="rank">${rk[m[2]]}</span> ${m[4]}</p></div></div>`;
const F=[['狙撃手',5,'動けないが、どんなに遠くの敵も撃てる。<b>2 ダメージ</b>','p_snipe'],['火薬',3,'駒が重なると、まわり 3×3 が大爆発。<b>3 ダメージ</b>','p_gun'],['鳥',2,'前の 3 マスへ動ける。炎も落とし穴も、空の上も平気','p_bird'],['巨人',5,'3×3 マスの大きな駒。3 回攻撃されるまで倒れない','p_giant']];
const p2=`<section class="page">${bg}${head(2,'MAGIC & FORGE','魔法と錬成駒')}
<div class="how"><div class="panel"><span class="d">エナジーのため方</span><br><b>1 秒に 1</b> たまる（最大 50）。棋士戦は、自分の番ごと。<br>手下を倒すと、もっと増える！</div><div class="panel"><span class="d">魔法は 3 種類</span><br><b>通常</b>…安くて使いやすい　<b>必殺</b>…大技<br><b>超常</b>…切り札。<span class="red">1 回の対局に 1 度だけ</span></div></div>
<div class="panel"><h2>魔法スキル<span>使える魔法は、ボスごとに 5 つ（弓矢は、要塞の HARD だけ）</span></h2><div class="magic">${M.map(mg).join('')}</div></div>
<div class="panel forge"><h2>錬成駒<span>エナジーで作って置くと、味方になって自動で戦う（棋士戦は、自分で動かす）</span></h2><div class="fg">${F.map(f=>`<div><img class="shot" src="img/${f[3]}.jpg"><h3>${f[0]}${cost(f[1])}</h3><p>${f[2]}</p></div>`).join('')}</div>
<div class="std"><b>将棋の駒</b>も作れる（ボスによる）：歩（2）　桂・香（4）　金・銀（6）　飛・角（10）<span class="sn"><b>棋士戦の狙撃</b>：駒で ${K('A')} → ${K('RB')} → 王将以外の敵で ${K('A')}</span></div></div>
${foot(2,'ダメージは、ボスに当てたときの値（棋士には HP がない）。ボム・隕石・破壊砲・火薬は、味方の駒もまきこむ')}</section>`;

const B=[
['赤鬼王','紅蓮の大鬼</small><small class="alt">HARD：黄鬼王<br>EX-HARD：黒鬼王','#7a1a1e','<img src="img/Boss_akaoni.png">','<img src="img/b_akaoni.jpg">','金棒を振り回す、巨大な鬼',['赤いマスに金棒が来る。離れてよけよう','「暴れ回り」は逃げ切ろう。そのあと止まる','小さい鬼は倒すとエナジーになる'],'盾・剣・ボム・隕石・停止世界','狙撃手・巨人・将棋の駒'],
['大将軍','鉄壁の陣の主','#1f2a63','<img src="img/Boss_daishogun.png">','<img src="img/b_dai.jpg">','大将軍と、兵も全滅させたら勝ち',['防壁のうしろの兵には、攻撃が届かない','「守備」の間は、大将軍にダメージが入らない'],'盾・剣・ボム・破壊砲・アンデッド・パラダイス','火薬・狙撃手・将棋の駒'],
['棋士','盤上の求道者','#0b4f49','<span class="d" style="font-size:52pt;line-height:25mm;color:#00a596">棋</span>','<img src="img/b_kishi.jpg">','棋士の王将を取るか、詰ませたら勝ち',[`1 手ずつ交互。王将で ${K('A')} → 光るマスで ${K('A')}`,'魔法も 1 手。錬成した駒も、自分で動かす','エナジーは自分の番ごと。駒を取ると増える','王将を取られる・詰む・同じ局面 4 回で負け'],'ワープ・盾・剣・破壊砲・停止世界','鳥・火薬・狙撃手・巨人（NORMAL だけ）'],
['要塞','大魔王の回廊</small><small class="alt">HARD：天空要塞<br>EX-HARD：月面要塞','#3b1458','<img src="img/Boss_yousai.png">','<img src="img/b_you1.jpg" style="width:38%;border-right:.4mm solid #fff"><img src="img/b_you2.jpg" style="width:62%">','5 つの階層をのぼって、最上階のボスを倒せ',['やることは、画面の左上に出る。王将の HP は 5','NORMAL の錬成は第 3 階層、魔法は第 4 階層から','NORMAL の第 4 階層は、剣とワープだけ使える',`NORMAL は番兵を倒すと歩が手に入る。${K('Y')} で置ける`,'EX-HARD は、回復アイテムで超常魔法も復活'],'ワープ・盾・剣・隕石・停止世界','歩・火薬・狙撃手・巨人'],
['飛竜','天空の覇者</small><small class="alt">ボス選択の画面で、<br>右へ進むと出てくる','#7a1a1e','<img src="img/Boss_hiryu.png">','<img src="img/b_hiryu.jpg">','空を舞う竜。炎の息から逃げろ',['奥は空。入れるのは、鳥と「翼」の王将だけ','突進で降りてきたところをねらう','空で隕石を当てると、ダメージ 2 倍で気絶'],'翼・盾・剣・隕石・停止世界','鳥・狙撃手']];
const p3=`<section class="page">${bg}${head(3,'BOSS RAID','ボス紹介')}
<div class="panel lv"><span class="d">難易度は 3 つ</span><div><b>NORMAL</b> → <b>HARD</b> → <b>EX-HARD</b>。はじめての人は、<b>赤鬼王の NORMAL</b> がおすすめ。<br>はやく倒すほど（棋士は少ないターンで勝つほど）高いランク！　<b>S・A・B・C</b></div></div>
${B.map((b,i)=>`<div class="boss b${i}" style="box-shadow:1.3mm 1.3mm 0 var(--r)"><div class="face" style="background:${b[2]}">${b[3]}<h3>${b[0]}</h3><small>${b[1]}</small></div><div class="pic">${b[4]}</div><div class="tx"><div class="lead">${b[5]}</div><ul>${b[6].map(x=>`<li>${x}</li>`).join('')}</ul><div class="use"><i>魔法</i>　${b[7]}<br><i>錬成</i>　${b[8]}</div></div></div>`).join('')}
${foot(3,'魔法と錬成駒が難易度で変わるのは、棋士の錬成（NORMAL だけ）と、要塞の HARD の魔法（翼・弓矢・盾・隕石・停止世界）')}</section>`;
fs.writeFileSync(path.join(__dirname,'index.html'),`<!DOCTYPE html><html lang="ja"><head><meta charset="utf-8"><title>真将棋盤戦 説明用紙</title><link rel="stylesheet" href="style.css"></head><body>${(p1+p2+p3).replace(/(\d) (?=[マ回ダ秒列つ階手度タ])/g,"$1\u00a0")}</body></html>`);
