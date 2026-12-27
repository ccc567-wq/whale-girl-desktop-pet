// 只检查 Git 索引中的字节，运行目录和机器上的凭据不在检查范围内。
// 需要 Node.js 18 或更新版本和 Git。可在 Windows、macOS 或 Linux 运行。
import { execFileSync } from 'node:child_process';
import { fileURLToPath } from 'node:url';
import { strict as assert } from 'node:assert';
import { createHash } from 'node:crypto';
const cwd=fileURLToPath(new URL('../',import.meta.url));
const git=(args,input)=>execFileSync('git',args,{cwd,input,maxBuffer:64*1024*1024});
const entries=git(['ls-files','--stage','-z']).toString('utf8').split('\0').filter(Boolean).map(row=>{
  const match=/^100644 ([0-9a-f]{40,64}) 0\t([^\t\r\n]+)$/.exec(row);
  assert(match,'只允许已解决合并冲突的常规文件');
  return {sha:match[1],name:match[2]};
});
assert(entries.length,'没有可检查的 Git 文件');
const allowed=[
  /^\.github\/workflows\/macos\.yml$/,
  /^macOS\/(?:Info\.plist|build\.sh|test\.sh|使用说明\.txt)$/,
  /^macOS\/Sources\/(?:App|Board|Checks|Pet|Tools|Voice)\.swift$/,
  /^(?:\.gitignore|\.gitattributes|build\.ps1|README\.md|THIRD_PARTY\.md)$/,
  /^docs\/[\p{L}\d_-]+\.md$/u,
  /^tests\/(?:Smoke\.cs|check-release\.mjs)$/,
  /^src\/Pet\/(?:(?:Core|Domain|Modules|Platform|UI)\/)?[\p{L}\d_-]+\.cs$/u,
  /^src\/GoalBoard\/(?:Core|Desktop|Editor|Gestures|Layout|Organizer)\.cs$/,
  /^src\/Wallpaper\/(?:每日壁纸|偏好|安全读图|图源|外部接口|推荐面板)\.cs$/,
  /^src\/Network\/(?:Cargo\.(?:toml|lock)|build\.rs|config\.example\.json|src\/[a-z_]+\.rs|ui\/index\.html)$/,
  /^assets\/(?:icon|flurry|work|poses|fish|rice|swim|wave|jump|speaker)\.png$/
];
const rules=[
  ['本机用户目录',/(?:[a-z]:[\\/]+(?:users|documents and settings)[\\/]+|\/(?:Users|home)\/)[^%$\s/\\]+/i],
  ['邮箱',/[\w.+-]{1,64}@[\w.-]+\.[a-z]{2,}/i],
  ['手机号',/(?<![\w.])1[3-9]\d{9}(?![\w.])/],
  ['身份号码',/(?<!\w)[1-9]\d{5}(?:19|20)\d{9}[\dXx](?!\w)/],
  ['会话或设备标识',/\b[0-9a-f]{8}(?:-[0-9a-f]{4}){3}-[0-9a-f]{12}\b|S-1-5-21-\d+-\d+-\d+-\d+/i],
  ['令牌或私钥',/(?:gh[pousr]_|github_pat_|sk-(?:proj-)?|xox[baprs]-|AKIA|AIza)[a-z0-9_-]{16,}|-----BEGIN (?:[A-Z]+ )*PRIVATE KEY|Bearer\s+[a-z0-9._-]{14,}/i],
  ['硬编码密钥',/(?:password|passwd|access_token|api[_-]?key|client_secret|secret)\s*["']?\s*[:=]\s*["'][^"']{7,}["']/i],
  ['链接内凭据',/https?:\/\/[^\s/:@]+:[^\s/@]+@|[?&](?:token|access_token|api_key|sig|key)=[a-z0-9_%.-]{8,}/i],
  ['内网地址',/\b(?:192\.168|10\.\d{1,3}|172\.(?:1[6-9]|2\d|3[01]))\.\d{1,3}\.\d{1,3}\b/],
  ['网络订阅链接',/\b(?:vmess|trojan|ss|vless|ssr|hysteria2):\/\//i]
];
const chunks=new Set(['IHDR','sRGB','pHYs','gAMA','IDAT','IEND']);
const batch=git(['cat-file','--batch'],entries.map(e=>e.sha+'\n').join(''));
const contents=new Map(),failed=[];
let offset=0,images=0;
for(const {name,sha} of entries){
  assert(allowed.some(re=>re.test(name)),'未列入清单的路径 '+name);
  const end=batch.indexOf(10,offset);
  const [id,kind,size]=batch.toString('ascii',offset,end).split(' ');
  assert.equal(id,sha);
  assert.equal(kind,'blob');
  const b=batch.subarray(end+1,end+1+Number(size));
  offset=end+2+b.length;
  if(name.endsWith('.png')){
    assert.equal(b.subarray(0,8).toString('hex'),'89504e470d0a1a0a');
    let i=8,last='';
    while(i<b.length){
      const n=b.readUInt32BE(i);
      last=b.toString('latin1',i+4,i+8);
      assert(chunks.has(last),'请复核 PNG 附加信息 '+name);
      i+=12+n;
      if(last==='IEND')break;
    }
    assert.equal(i,b.length);
    assert.equal(last,'IEND');
    images++;
  }else{
    const s=new TextDecoder('utf-8',{fatal:true}).decode(b);
    assert(!s.includes('\0'),'文本中有二进制字节 '+name);
    contents.set(name,s);
    s.split('\n').forEach((line,i)=>{
      for(const [why,rule] of rules)if(rule.test(line))failed.push([name,i+1,why].join(' '));
    });
  }
}
assert.equal(images,10);
assert.equal(offset,batch.length);
const required={
  'macOS/Sources/App.swift':['目标画板','ActivityMonitor','消息','收藏当前壁纸'],
  'macOS/Sources/Pet.swift':['MascotView','陪我','工作','focus(minutes:'],
  'macOS/Sources/Tools.swift':['SQLITE_OPEN_READONLY','codex://threads/','setDesktopImageURL','NWPathMonitor'],
  'macOS/Sources/Board.swift':['func undo()','class Board'],
  'macOS/Sources/Checks.swift':['Checks','read-only fixtures'],
  'macOS/Sources/Voice.swift':['requiresOnDeviceRecognition = true','requestAccess(for: .audio)'],
  'macOS/Info.plist':['NSMicrophoneUsageDescription','NSSpeechRecognitionUsageDescription'],
  'macOS/build.sh':['arm64 x86_64','codesign --verify'],
  'macOS/test.sh':['--self-test','shasum -a 256 -c'],
  'macOS/使用说明.txt':['听写','隐私'],
  '.github/workflows/macos.yml':['contents: read','macos-15-intel'],
  'src/Pet/集成.cs':['陪我','OpenBoard()','NetworkPanel','Argus\\argus.exe','AddWallpaperKeys','VoiceButton','BuildInbox'],
  'src/Pet/提醒.cs':['codex://threads/','unreadOnly'],
  'src/Pet/Platform/WeTypeVoice.cs':['VoiceChord','SendInput'],
  'src/Pet/Platform/SqliteReadOnlyClient.cs':['WHALEPET_CODEX','if(!CodexEnabled)'],
  'src/Pet/Platform/WallpaperService.cs':['"favorite":"next"'],
  'src/GoalBoard/Core.cs':['class Project','class Store'],
  'src/Wallpaper/每日壁纸.cs':['"favorite"','"next"'],
  'src/Network/src/main.rs':['mod diagnostics;','mod worker;'],
  'THIRD_PARTY.md':['Ray-lea/Argus','2dust/v2rayN'],
  'docs/平台兼容性.md':['macOS','Linux'],
  'README.md':['build.ps1']
};
for(const [name,markers] of Object.entries(required)){
  for(const marker of markers)assert(contents.get(name)?.includes(marker),'请核对入口 '+name+' '+marker);
}
const cfg=JSON.parse(contents.get('src/Network/config.example.json'));
assert.equal(cfg.AllowWifiRestart,false);
assert.equal(cfg.GuardMode,'ManualOnly');
assert.deepEqual(cfg.WifiAdapterAllowList,[]);
assert.deepEqual(cfg.AdditionalMainPaths,[]);
for(const item of [...cfg.ProxyTargets,...cfg.DirectTargets]){
  const url=new URL(item.Url);
  assert(url.protocol==='https:'&&!url.username&&!url.password&&!url.search&&!url.hash);
}
if(failed.length){console.error(failed.join('\n'));process.exit(1)}
const digest=createHash('sha256').update(entries.map(e=>e.name+'\0'+e.sha+'\n').join('')).digest('hex');
console.log('PASS',entries.length,'个 Git 文件，含',images,'张 PNG。清单 SHA-256',digest);
