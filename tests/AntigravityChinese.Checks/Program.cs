using System.Diagnostics;
using System.IO.Compression;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using AntigravityChinese.Core;

var checks = new (string Name, Action Run)[]
{
    ("界面替换保留业务字段、动态求值和专业名称", CheckJavaScript),
    ("构建位置变化复用译文，未知文案保持原样", CheckStableIdentity),
    ("配置标签与状态函数只在显示处汉化，内部值和求值次数保持", CheckDisplayValues),
    ("组件参数、作用域和界面配置保留身份及可编辑内容", CheckUiConfiguration),
    ("服务配额文案显示中文，保留数据、型号与未知句子", CheckServiceDisplay),
    ("项目默认文案、菜单引用与空状态完整汉化，保留项目名称和事件", CheckProjectDisplay),
    ("设置选项与说明只转换最终显示，保留选中映射和权限回调", CheckSettingOptions),
    ("截图漏翻的侧栏、缓存文案、对比度和系统命令说明完整显示中文", CheckMissingUi),
    ("新版输入提示、侧栏分页和环境标签汉化，保留用户内容和内部身份", CheckUpdatedUi),
    ("快捷键命令和分类仅在显示处汉化，默认搜索提示不覆盖自定义内容", CheckShortcutDisplay),
    ("2.33.0 的 PR 概览、查找命令和 PDF 文本选择可正确汉化", Check2330Display),
    ("2.33.0 漏翻补齐与双重翻译冲突修复", Check2330CoverageAndFixes),
    ("2.34.0 的 MCP 应用标签和子智能体提示保留动态标题", Check2340Display),
    ("2.35.0 的收件箱与工具提示只修改显示内容", Check2350Display),
    ("新版命令描述、局部配额与复数后缀等 2.32.1 回归修复", Check2321Regressions),
    ("未知版本安装、重复汉化和恢复保持资源完整", CheckInstall),
    ("写入失败回滚，更新后拒绝旧备份覆盖", CheckRecovery),
    ("原生加载适配绑定本机服务并保留 WSL 行为", CheckNativeHook)
};
try
{
    foreach (var (name, run) in checks) { run(); Console.WriteLine("通过：" + name); }
    return 0;
}
catch (Exception e) { Console.Error.WriteLine(e); return 1; }

static void Assert(bool ok, string message) { if (!ok) throw new Exception(message); }
static void Reject(Action run)
{
    try { run(); } catch (Exception e) when (e is IOException or InvalidDataException) { return; }
    throw new Exception("预期操作应安全停止。");
}
static string Node(string code)
{
    var start = new ProcessStartInfo("node") { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add("-"); using var process = Process.Start(start)!;
    process.StandardInput.Write(code); process.StandardInput.Close();
    var output = process.StandardOutput.ReadToEnd(); var error = process.StandardError.ReadToEnd(); process.WaitForExit();
    if (process.ExitCode != 0) throw new Exception(error); return output.Trim();
}
static void Check2330Display()
{
    const string code = """
    globalThis.element=(tag,props)=>({tag,props});
    const github={id:'github',sidebar:{displayOption:{label:'Pull Requests',persistentKey:'conversationDecorationPullRequests',defaultOn:false}},overview:{header:'Pull Requests',ownsUrl:url=>url.startsWith('https://github.com/')},HoverCard(){}};
    const other={id:'other',sidebar:{displayOption:{label:'Pull Requests',persistentKey:'otherKey'}},overview:{header:'Pull Requests',ownsUrl:url=>false},HoverCard(){}};
    const flags={draft:'Draft',open:'Open',merged:'Merged',closed:'Closed'};
    const commands={focusInput:{label:'Focus Input'},zoomReset:{label:'Reset Zoom'},findInPane:{label:'Find in Pane',accelerator:'CmdOrCtrl+F'}};
    function pullRequestTitle(status,needsConnection){return needsConnection?'Connect GitHub':status?.title||status?.unavailableMessage||(status===undefined?'Loading…':status===null?'PR details unavailable':'(no title)');}
    function toggle(enabled){return element('button',{'aria-label':enabled?'Disable Text Selection':'Enable Text Selection',title:enabled?'Disable Text Selection':'Enable Text Selection',onClick:()=>enabled});}
    function payload(element,enabled){return element('button',{'aria-label':enabled?'Disable Text Selection':'Enable Text Selection',title:enabled?'Disable Text Selection':'Enable Text Selection'});}
    console.log(JSON.stringify({github,other,flags,commands,off:toggle(false),on:toggle(true),raw:payload(globalThis.element,false),closed:toggle(false).props.onClick(),owned:github.overview.ownsUrl('https://github.com/owner/repo/pull/1'),missing:pullRequestTitle(null,false),title:pullRequestTitle({title:'PR details unavailable'},false)}));
    """;
    var labels = new Dictionary<string, string>
    {
        ["Pull Requests"] = "拉取请求", ["Draft"] = "草稿", ["Open"] = "开放",
        ["Merged"] = "已合并", ["Closed"] = "已关闭", ["Find in Pane"] = "在面板中查找",
        ["Connect GitHub"] = "连接 GitHub", ["Loading…"] = "正在加载…",
        ["PR details unavailable"] = "无法查看 PR 详情", ["(no title)"] = "（无标题）",
        ["Disable Text Selection"] = "禁用文本选择", ["Enable Text Selection"] = "启用文本选择"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => labels[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map)));
    var value = result.RootElement;
    var github = value.GetProperty("github"); var option = github.GetProperty("sidebar").GetProperty("displayOption");
    Assert(option.GetProperty("label").GetString() == "拉取请求" &&
        github.GetProperty("overview").GetProperty("header").GetString() == "拉取请求" &&
        value.GetProperty("other").GetProperty("overview").GetProperty("header").GetString() == "Pull Requests" &&
        option.GetProperty("persistentKey").GetString() == "conversationDecorationPullRequests" &&
        value.GetProperty("owned").GetBoolean(), "PR 显示标签漏译，或改变了侧栏设置项与 URL 判断。");
    Assert(value.GetProperty("missing").GetString() == "无法查看 PR 详情" &&
        value.GetProperty("title").GetString() == "PR details unavailable", "PR 卡片的缺省标题漏译，或改动了实际标题。");
    var find = value.GetProperty("commands").GetProperty("findInPane");
    Assert(find.GetProperty("label").GetString() == "在面板中查找" &&
        find.GetProperty("accelerator").GetString() == "CmdOrCtrl+F" &&
        value.GetProperty("flags").GetProperty("merged").GetString() == "已合并", "查找快捷键或 PR 状态显示不正确。");
    Assert(value.GetProperty("on").GetProperty("props").GetProperty("aria-label").GetString() == "禁用文本选择" &&
        value.GetProperty("off").GetProperty("props").GetProperty("title").GetString() == "启用文本选择" &&
        value.GetProperty("raw").GetProperty("props").GetProperty("title").GetString() == "Enable Text Selection" &&
        !value.GetProperty("closed").GetBoolean(), "PDF 文本选择按钮的显示或操作行为不正确。");
}
static void Check2330CoverageAndFixes()
{
    const string code = """
    const D={useMemo:f=>f(),createElement:(tag,props,...children)=>typeof tag==='function'?tag({...(props||{}),children}):({tag,props,children})};
    const sections=new Map([['App',{sections:[{title:'General',settings:['keep']}]}]]);
    function AppSection({screen:a,sectionTitle:b}){var c=sections.get(a);c=c?.sections.find(d=>d.title===b);return c?D.createElement('section',{title:c.title}):null;}
    const Notify=({title:a='Notifications'})=>D.createElement('section',{title:a});
    const Adv=({label:b='Advanced Settings'})=>D.createElement('span',null,b);
    const OtherDefault=({title:a='Notifications'})=>a;
    const OV={automation:{title:'Automations',sidebarLabel:'Automations',searchPlaceholder:'Search automations...',emptyMessageSingular:'automation',emptyMessagePlural:'automations'}};
    function EmptyAuto(a){const t=OV[a];return D.createElement('p',null,'No ',t.emptyMessagePlural,' yet');}
    const rj=Object.fromEntries(Object.entries({openConvoPicker:{label:'Open Conversation Picker'},submitPrompt:{label:'Submit Prompt (Alternate to Enter)'}}).map(([a,b])=>[a,{id:a,...b}]));
    const nRb=[{commandId:'openConvoPicker',category:'navigation'},{commandId:'submitPrompt',category:'conversation',description:'Enter always submits. This adds a second shortcut.'}];
    const oRb={navigation:'Navigation',conversation:'Conversation'};
    function Shortcuts(){return nRb.map(item=>D.createElement('row',{commandId:item.commandId,label:rj[item.commandId].label,description:item.description,bindings:[],onSaveBinding:()=>{},onResetToDefault:()=>{}}));}
    const O6=[{named:a=>`Welcome back, ${a}. Where should we pick up?`,unnamed:'Welcome back. Where should we pick up?'}];
    function Kza(os){switch(os){case 'macos':return 'Reveal in Finder';default:return 'Show in File Explorer';}}
    const RC={default:{label:'Default',description:'Ask.',prefValues:{}},auto:{label:'Auto',description:'Auto.',prefValues:{}}};
    function Q7a(a){if(a.length!==0)return `${a.map(b=>RC[b].label).join(' and ')} ${a.length>1?'need':'needs'} the terminal sandbox, which isn't available on this host.`;}
    function ISb(raw){var c=[{value:2,slug:'non-technical',label:raw.project4k.title,description:raw.project4k.description},{value:1,slug:'developer',label:raw.default.title,description:raw.default.description}];return c.map(p=>D.createElement('card',{'aria-label':p.label},D.createElement('span',null,p.label),D.createElement('div',null,p.description)));}
    function Pz({variant:a='secondary',tooltip:d,children:k,'aria-label':l}){return{inner:D.createElement('span',null,k),aria:l,tip:d};}
    const details=Pz({variant:'secondary',children:'Details'});
    const tabs=[{id:'local',label:'This Computer'},{id:'cloud',label:'Remote'}];
    const tabView=D.createElement('tabs',{tabs,selectedId:'local',onSelect:()=>{}});
    const opts=[{value:'local',label:'This Computer'},{value:'remote',label:'Remote'}];
    const optView=D.createElement('seg',{options:opts,value:'local',onValueChange:()=>{}});
    const u=[];let B;(B=false?'x':'No conversations yet')&&u.push({type:'empty-placeholder',id:'e1',groupId:'g1',label:B,isIndented:false});
    const menuCfg={copyLabel:'Copy Project Name',onCopyClick:()=>{},deleteLabel:'Delete Project',onDeleteClick:()=>{}};
    const eyebrow=c=>D.createElement('span',{'data-testid':'featured-carousel-eyebrow'},c);
    function Quota({label:l,remainingFraction:r,refreshText:h,disabled:d}){return D.createElement('div',{description:h},l);}
    function Plan(s){return D.createElement('div',null,s.userTier.upgradeSubscriptionText);}
    console.log(JSON.stringify({
      appSec:AppSection({screen:'App',sectionTitle:'General'}).props.title,
      sectionRaw:sections.get('App').sections[0].title,
      notify:Notify({}).props.title,
      notifyCustom:Notify({title:'Notifications'}).props.title,
      adv:Adv({}).children[0],
      otherDefault:OtherDefault({}),
      emptyAuto:EmptyAuto('automation').children[0],
      ovRawPlural:OV.automation.emptyMessagePlural,
      shortcuts:Shortcuts().map(r=>({label:r.props.label,desc:r.props.description})),
      rjRaw:rj.openConvoPicker.label,
      greetingNamed:O6[0].named('yexi'),
      greetingUnnamed:O6[0].unnamed,
      fileMgr:Kza('windows'),
      sandbox:Q7a(['default','auto']),
      rcRaw:RC.default.label,
      modes:ISb({project4k:{title:'Knowledge Work',description:'Simplified interface for research, writing, and everyday tasks.'},default:{title:'Software Engineering',description:'Full interface for coding, developer tools, and managing agents.'}}),
      details:details.inner.children[0],
      tabs:tabView.props.tabs.map(t=>t.label),
      opts:optView.props.options.map(o=>o.label),
      emptyRow:u[0].label,
      menuCfg,
      eyebrow:eyebrow('Featured').children[0],
      eyebrowOther:eyebrow('Custom Shelf').children[0],
      quota5h:Quota({label:'Five Hour Limit Remaining',remainingFraction:0.9,refreshText:'You have used some of your 5-hour limit, it will fully refresh in 3 hours, 43 minutes.',disabled:false}).props.description,
      planUltra:Plan({userTier:{upgradeSubscriptionText:'You are subscribed to the best Google AI plan.'}}).children[0]
    }));
    """;
    var dict = new Dictionary<string, string>
    {
        ["General"] = "常规", ["Notifications"] = "通知", ["Advanced Settings"] = "高级设置",
        ["Automations"] = "自动化", ["Search automations..."] = "搜索自动化…", ["No automations yet"] = "暂无自动化",
        ["Open Conversation Picker"] = "打开对话选择器", ["Submit Prompt (Alternate to Enter)"] = "提交提示词（Enter 备用键）",
        ["Enter always submits. This adds a second shortcut."] = "按 Enter 始终会提交；此项用于添加第二组快捷键。",
        ["Welcome back, ⟪AGC0⟫. Where should we pick up?"] = "欢迎回来，⟪AGC0⟫。接下来从哪里继续？",
        ["Welcome back. Where should we pick up?"] = "欢迎回来。接下来从哪里继续？",
        ["Reveal in Finder"] = "在访达中显示", ["Show in File Explorer"] = "在文件资源管理器中显示",
        ["Default"] = "默认", ["Auto"] = "自动", [" and "] = "和",
        ["⟪AGC0⟫ ⟪AGC1⟫ the terminal sandbox, which isn't available on this host."] = "⟪AGC0⟫⟪AGC1⟫模式需要终端沙盒，当前主机不支持。",
        ["Knowledge Work"] = "知识工作", ["Simplified interface for research, writing, and everyday tasks."] = "精简界面，适合研究、写作与日常事务。",
        ["Software Engineering"] = "软件工程", ["Full interface for coding, developer tools, and managing agents."] = "完整界面，适合编程、开发工具与智能体管理。",
        ["Project 4K"] = "Project 4K", ["Project 4K interface without developer tooling."] = "不含开发工具的精简界面。",
        ["The full developer experience."] = "完整开发体验。",
        ["Details"] = "详情", ["This Computer"] = "此计算机", ["Remote"] = "远程",
        ["No conversations yet"] = "暂无对话", ["Copy Project Name"] = "复制项目名称", ["Delete Project"] = "删除项目",
        ["Featured"] = "精选",
        ["Five Hour Limit Remaining"] = "5 小时剩余额度",
        ["You have used some of your 5-hour limit, it will fully refresh in ⟪AGC0⟫."] = "5 小时额度已使用部分，将在 ⟪AGC0⟫后完全重置。",
        ["You are subscribed to the best Google AI plan."] = "你已订阅最高级别的 Google AI 套餐。",
        ["⟪AGC0⟫ hours"] = "⟪AGC0⟫ 小时", ["⟪AGC0⟫ minutes"] = "⟪AGC0⟫ 分钟"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.Where(t => dict.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => dict[t.Source]);
    using var doc = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map)));
    var v = doc.RootElement;
    Assert(v.GetProperty("appSec").GetString() == "常规" && v.GetProperty("sectionRaw").GetString() == "General", "tNb 应用设置分组标题未汉化，或改动了原始配置。");
    Assert(v.GetProperty("notify").GetString() == "通知" && v.GetProperty("notifyCustom").GetString() == "Notifications" &&
        v.GetProperty("adv").GetString() == "高级设置" && v.GetProperty("otherDefault").GetString() == "Notifications", "组件解构默认属性未正确汉化，或误改自定义传参及非显示函数。");
    Assert(v.GetProperty("emptyAuto").GetString() == "暂无自动化" && v.GetProperty("ovRawPlural").GetString() == "automations", "自动化空状态出现双重翻译冲突。");
    Assert(v.GetProperty("shortcuts")[0].GetProperty("label").GetString() == "打开对话选择器" &&
        v.GetProperty("shortcuts")[1].GetProperty("label").GetString() == "提交提示词（Enter 备用键）" &&
        v.GetProperty("shortcuts")[1].GetProperty("desc").GetString() == "按 Enter 始终会提交；此项用于添加第二组快捷键。" &&
        v.GetProperty("rjRaw").GetString() == "Open Conversation Picker", "Object.fromEntries 快捷键表或说明未汉化，或改动了原始表。");
    Assert(v.GetProperty("greetingNamed").GetString() == "欢迎回来，yexi。接下来从哪里继续？" &&
        v.GetProperty("greetingUnnamed").GetString() == "欢迎回来。接下来从哪里继续？", "首页欢迎语未汉化。");
    Assert(v.GetProperty("fileMgr").GetString() == "在文件资源管理器中显示", "文件管理器标签未汉化。");
    Assert(v.GetProperty("sandbox").GetString() == "默认和自动模式需要终端沙盒，当前主机不支持。" && v.GetProperty("rcRaw").GetString() == "Default", "终端沙盒提示未汉化或改动了权限预设源数据。");
    Assert(v.GetProperty("modes")[0].GetProperty("children")[0].GetProperty("children")[0].GetString() == "知识工作" &&
        v.GetProperty("modes")[1].GetProperty("children")[1].GetProperty("children")[0].GetString() == "完整界面，适合编程、开发工具与智能体管理。", "界面布局模式文案未汉化。");
    Assert(v.GetProperty("details").GetString() == "详情" &&
        v.GetProperty("tabs")[0].GetString() == "此计算机" && v.GetProperty("opts")[1].GetString() == "远程" &&
        v.GetProperty("emptyRow").GetString() == "暂无对话" &&
        v.GetProperty("menuCfg").GetProperty("copyLabel").GetString() == "复制项目名称" &&
        v.GetProperty("eyebrow").GetString() == "精选" && v.GetProperty("eyebrowOther").GetString() == "Custom Shelf", "按钮/选项卡/侧栏空状态/项目菜单/精选眉标未正确汉化。");
    Assert(v.GetProperty("quota5h").GetString() == "5 小时额度已使用部分，将在 3 小时 43 分钟后完全重置。" &&
        v.GetProperty("planUltra").GetString() == "你已订阅最高级别的 Google AI 套餐。", "5 小时配额或 Ultra 套餐说明未汉化。");
}
static void Check2350Display()
{
    const string code = """
    function sidebar(hide){
      return [{id:'inbox-main',label:'Inbox',dataTitle:'Inbox',...(hide?{}:{emptyLabel:'All caught up'}),items:[]},
        {id:'inbox-working',label:'Working',dataTitle:'Working',items:[]},
        {id:'inbox-resolved',label:'Resolved',dataTitle:'Resolved',items:[]}];
    }
    function toolbar(rtl){return rtl?'Switch to default text direction':'Switch to RTL text direction';}
    function locked(running){return [running?'Model cannot be changed while the agent is running':void 0,
      running?'Permissions cannot be changed while the agent is running':void 0];}
    function modelNote(running,sideQuestion){
      return running?sideQuestion?'Applies to /btw and messages sent after this turn':'Applies to messages sent after this turn':void 0;
    }
    function waiting({taskTitles,subagents}){
      const kinds=[];
      if(subagents)kinds.push(subagents===1?'1 subagent':`${subagents} subagents`);
      if(taskTitles.length)kinds.push(taskTitles.length===1?'1 background task':`${taskTitles.length} background tasks`);
      return kinds.length?kinds.join(' and ')+': '+taskTitles.join(', '):'background work';
    }
    const ui={createElement:(tag,props)=>props};
    function languageControl(name,action){
      return ui.createElement('button',{'aria-label':action==='remove'?`Remove ${name}`:`Move ${name} ${action}`,onClick:()=>action});
    }
    const language=languageControl('中文','earlier');
    console.log(JSON.stringify({shown:sidebar(false),hidden:sidebar(true),directions:[toolbar(false),toolbar(true)],
      running:locked(true),idle:locked(false),summary:waiting({taskTitles:['1 background task'],subagents:2}),
      languageLabel:language['aria-label'],action:language.onClick(),
      modelNotes:[modelNote(true,true),modelNote(true,false),modelNote(false,true)]}));
    """;
    var translations = new Dictionary<string, string>
    {
        ["Inbox"] = "收件箱", ["Working"] = "运行中", ["Resolved"] = "已处理", ["All caught up"] = "没有待处理的对话",
        ["Switch to RTL text direction"] = "切换为从右到左的阅读方向",
        ["Switch to default text direction"] = "恢复默认阅读方向",
        ["Model cannot be changed while the agent is running"] = "智能体运行时无法切换模型",
        ["Permissions cannot be changed while the agent is running"] = "智能体运行时无法更改权限",
        ["Applies to /btw and messages sent after this turn"] = "适用于 /btw 以及本轮结束后发送的消息",
        ["Applies to messages sent after this turn"] = "适用于本轮结束后发送的消息",
        ["1 subagent"] = "1 个子智能体", ["⟪AGC0⟫ subagents"] = "⟪AGC0⟫ 个子智能体",
        ["1 background task"] = "1 项后台任务", ["⟪AGC0⟫ background tasks"] = "⟪AGC0⟫ 项后台任务",
        ["background work"] = "后台工作", [" and "] = "和",
        ["earlier"] = "向前移动", ["later"] = "向后移动", ["Remove ⟪AGC0⟫"] = "移除 ⟪AGC0⟫",
        ["Move ⟪AGC0⟫ ⟪AGC1⟫"] = "调整 ⟪AGC0⟫：⟪AGC1⟫"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map)));
    var value = result.RootElement;
    var groups = value.GetProperty("shown");
    Assert(groups[0].GetProperty("label").GetString() == "收件箱" &&
        groups[0].GetProperty("emptyLabel").GetString() == "没有待处理的对话" &&
        groups[1].GetProperty("label").GetString() == "运行中" &&
        groups[2].GetProperty("label").GetString() == "已处理" &&
        groups[2].GetProperty("id").GetString() == "inbox-resolved" &&
        groups[2].GetProperty("dataTitle").GetString() == "Resolved" &&
        !value.GetProperty("hidden")[0].TryGetProperty("emptyLabel", out _), "收件箱分组漏译，或改动了分组标识及显示条件。");
    Assert(value.GetProperty("directions")[0].GetString() == "切换为从右到左的阅读方向" &&
        value.GetProperty("directions")[1].GetString() == "恢复默认阅读方向" &&
        value.GetProperty("running")[0].GetString() == "智能体运行时无法切换模型" &&
        value.GetProperty("running")[1].GetString() == "智能体运行时无法更改权限" &&
        value.GetProperty("idle").EnumerateArray().All(item => item.ValueKind == JsonValueKind.Null), "切换或锁定提示的显示行为不正确。");
    Assert(value.GetProperty("summary").GetString() == "2 个子智能体和1 项后台任务: 1 background task",
        "排队消息等待原因漏译，或改动了任务标题。");
    Assert(value.GetProperty("languageLabel").GetString() == "调整 中文：向前移动" &&
        value.GetProperty("action").GetString() == "earlier", "听写语言排序提示漏译，或改动了排序操作。");
    var notes = value.GetProperty("modelNotes");
    Assert(notes[0].GetString() == "适用于 /btw 以及本轮结束后发送的消息" &&
        notes[1].GetString() == "适用于本轮结束后发送的消息" &&
        notes[2].ValueKind == JsonValueKind.Null, "模型切换提示漏译，或改动了显示条件。");
}
static void Check2340Display()
{
    const string code = """
    const panel={hasSidebar:false,accessibilityLabel:'MCP App',getTabTitle:a=>a.type!=='mcpAppView'?'MCP App':a.mcpAppView.title||a.mcpAppView.toolName,getTabIcon:()=> 'extension'};
    function hint(title,subtitle){return title&&subtitle?`Open Subagent: ${title} (${subtitle})`:`Open Subagent: ${title||subtitle}`;}
    console.log(JSON.stringify({
      label:panel.accessibilityLabel,fallback:panel.getTabTitle({}),
      title:panel.getTabTitle({type:'mcpAppView',mcpAppView:{title:'MCP App'}}),
      tool:panel.getTabTitle({type:'mcpAppView',mcpAppView:{toolName:'get_data'}}),
      hint:hint('Read Docs','Research'),simpleHint:hint('Search')
    }));
    """;
    var translations = new Dictionary<string, string>
    {
        ["MCP App"] = "MCP 应用",
        ["Open Subagent: ⟪AGC0⟫ (⟪AGC1⟫)"] = "打开子智能体：⟪AGC0⟫（⟪AGC1⟫）",
        ["Open Subagent: ⟪AGC0⟫"] = "打开子智能体：⟪AGC0⟫"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map)));
    var value = result.RootElement;
    Assert(value.GetProperty("label").GetString() == "MCP 应用" &&
        value.GetProperty("fallback").GetString() == "MCP 应用" &&
        value.GetProperty("title").GetString() == "MCP App" &&
        value.GetProperty("tool").GetString() == "get_data", "MCP 应用标签漏译，或改动了动态标题。");
    Assert(value.GetProperty("hint").GetString() == "打开子智能体：Read Docs（Research）" &&
        value.GetProperty("simpleHint").GetString() == "打开子智能体：Search", "子智能体提示漏译，或改动了动态标题。");
}
static void CheckJavaScript()
{
    const string code = "let effects=0;const load=()=>++effects;const business={label:'Delete',message:'Refresh GitHub token'};const React={createElement:(tag,props,...children)=>({tag,props,children})};const style=React.createElement('style',null,'body { color: red; }');const example=React.createElement('code',null,'git commit');const highlighted=React.createElement('pre',null,React.createElement('code',null,React.createElement('span',{className:'variable'},'name')));const payload=React.createElement('component',{language:'typescript',text:'const name = value;'});const view=React.createElement('button',{title:'Refresh GitHub token',onClick:()=>effects++},`Used ${load()} tokens`);view.props.onClick();console.log(JSON.stringify({view,business,effects,style,example,highlighted,payload}));";
    var groups = JavaScriptUi.Extract(code, "web/main.js");
    var texts = groups.SelectMany(g => g.Texts).ToList();
    Assert(!texts.Any(t => t.Source is "name" or "const name = value;"), "高亮代码或代码组件载荷进入了普通界面翻译。");
    var map = texts.ToDictionary(t => t.Key, t => t.Source == "Refresh GitHub token" ? "刷新 GitHub token" : "已使用 ⟪AGC0⟫ tokens");
    var patched = JavaScriptUi.Apply(code, texts, map);
    using var result = JsonDocument.Parse(Node(patched)); var root = result.RootElement;
    Assert(root.GetProperty("effects").GetInt32() == 2, "动态表达式或事件副作用发生变化。");
    Assert(root.GetProperty("business").GetProperty("message").GetString() == "Refresh GitHub token", "误改业务字段。");
    Assert(root.GetProperty("style").GetProperty("children")[0].GetString() == "body { color: red; }" && root.GetProperty("example").GetProperty("children")[0].GetString() == "git commit", "误翻译样式或代码示例。");
    Assert(root.GetProperty("highlighted").GetProperty("children")[0].GetProperty("children")[0].GetProperty("children")[0].GetString() == "name" &&
        root.GetProperty("payload").GetProperty("props").GetProperty("text").GetString() == "const name = value;", "高亮代码或代码组件载荷发生改变。");
    const string tokenCode = "const A={createElement:(tag,props,...children)=>({children})};const tokens=[{text:'name',color:'variable'}];const preview=A.createElement('div',{className:'font-mono text-sm',style:{whiteSpace:'pre'}},tokens.map(token=>A.createElement('span',null,token.text)));console.log(JSON.stringify(preview));";
    Assert(JavaScriptUi.Extract(tokenCode, "web/main.js").Count == 0, "以 div 和语法 token 绘制的代码预览被当成普通界面文本。");
    Assert(root.GetProperty("view").GetProperty("props").GetProperty("title").GetString() == "刷新 GitHub token", "界面标题未正确显示。");
    Assert(root.GetProperty("view").GetProperty("children")[0].GetString() == "已使用 1 tokens", "动态文案改变。");
    var template = texts.Single(t => t.Shape == "template"); map[template.Key] = "已使用 tokens";
    Reject(() => JavaScriptUi.Apply(code, texts, map));
    const string termsCode = "const A={createElement:(tag,props,...children)=>({children})};console.log(JSON.stringify(A.createElement('div',null,'Alt text','Read URLs','Close all windows')));";
    var termTexts = JavaScriptUi.Extract(termsCode, "web/main.js").SelectMany(g => g.Texts).ToList();
    var labels = new Dictionary<string, string> { ["Alt text"] = "替代文本", ["Read URLs"] = "读取 URL", ["Close all windows"] = "关闭所有窗口" };
    var termMap = termTexts.ToDictionary(t => t.Key, t => labels[t.Source]);
    using var termsResult = JsonDocument.Parse(Node(JavaScriptUi.Apply(termsCode, termTexts, termMap)));
    Assert(termsResult.RootElement.GetProperty("children").EnumerateArray().Select(t => t.GetString()).SequenceEqual(labels.Values),
        "普通词义或英文复数被误当成品牌、快捷键而阻断正常汉化。");
}
static void CheckStableIdentity()
{
    const string code = "A.createElement('button',{title:'Copy'},'Copy');";
    var first = JavaScriptUi.Extract(code, "web/main-oldhash.js").SelectMany(g => g.Texts).ToList();
    var nextCode = "const release=101;\n" + code + "A.createElement('div',null,'New upstream feature');";
    var next = JavaScriptUi.Extract(nextCode, "web/main-newhash.js").SelectMany(g => g.Texts).ToList();
    var map = first.DistinctBy(t => t.Key).ToDictionary(t => t.Key, _ => "复制");
    var patched = JavaScriptUi.Apply(nextCode, next, map);
    Assert(patched.Contains("New upstream feature", StringComparison.Ordinal) && patched.Contains("复制", StringComparison.Ordinal), "新版本没有部分应用并保留新增原文。");
    Assert(first.Select(t => t.Key).SequenceEqual(next.Take(first.Count).Select(t => t.Key)), "构建位置进入了长期身份。");
    var originalGroup = JavaScriptUi.Extract(code, "web/main.js").Single();
    var package = new TranslationPackage(originalGroup.Texts.DistinctBy(t => t.Key)
        .Select(t => new TranslationEntry(t.Key, t.Source, "复制", originalGroup.Kind, t.Role, t.Shape)).ToList());
    var changed = JavaScriptUi.Extract("A.createElement('button',{title:'Copy'},'Copy','Added upstream');", "web/new.js").Single();
    var matcher = new TranslationMatcher(package);
    Assert(changed.Texts.Where(t => t.Source == "Copy").All(t => matcher.Find(t, changed.Kind) == "复制") &&
        matcher.Find(changed.Texts.Single(t => t.Source == "Added upstream"), changed.Kind) is null, "相邻新文案阻断了可复用的已知译文。");
    const string moved = "const A={createElement:(tag,props,...children)=>({props,children})};const label='Copy';const view=A.createElement('button',{title:label},label);console.log(JSON.stringify({view,label}));";
    var movedGroups = JavaScriptUi.Extract(moved, "web/new.js"); var movedTexts = movedGroups.SelectMany(g => g.Texts).ToList();
    var movedMap = movedGroups.SelectMany(g => g.Texts.Select(t => (Text: t, Translation: matcher.Find(t, g.Kind))))
        .Where(p => p.Translation is not null).DistinctBy(p => p.Text.Key).ToDictionary(p => p.Text.Key, p => p.Translation!);
    using var movedResult = JsonDocument.Parse(Node(JavaScriptUi.Apply(moved, movedTexts, movedMap)));
    Assert(movedResult.RootElement.GetProperty("view").GetProperty("children")[0].GetString() == "复制" && movedResult.RootElement.GetProperty("label").GetString() == "Copy", "上游将文案移入变量后失去已有译文，或改变了内部值。");
    package.Entries.Add(package.Entries.First() with { Key = "another-context", Translation = "复制内容" });
    Assert(new TranslationMatcher(package).Find(changed.Texts.First(t => t.Source == "Copy" && t.Role == package.Entries[0].Role), changed.Kind) is null,
        "有歧义的跨语境译文仍被盲目复用。");
}
static void CheckInstall()
{
    using var fixture = new Fixture();
    var originalAsar = AsarArchive.FileHash(fixture.App.Asar); var originalServer = AsarArchive.FileHash(fixture.App.Server);
    var prepared = fixture.Prepare(); Assert(prepared.Receipt.BundleHash is not null, "未生成主界面原生资源包。"); PatchInstaller.Apply(prepared);
    var expanded = ExpandedWebBundle.DirectoryPath(fixture.App, prepared.Receipt.BundleHash!);
    using (var bundle = EmbeddedWebBundle.Open(fixture.App.Server))
        foreach (var name in bundle.Files.Where(name => name.Contains('/')))
            Assert(File.ReadAllBytes(Path.Combine(expanded, name)).SequenceEqual(bundle.Read(name)), "安装后子目录资源与原件不同：" + name);
    using (var asar = new AsarArchive(fixture.App.Asar))
        Assert(asar.ReadText("dist/menu.js").Contains("复制", StringComparison.Ordinal), "桌面菜单未写入。");
    Assert(PatchInstaller.FindApplied(fixture.App, fixture.Data) is not null, "应用状态未确认。");
    var hash = AsarArchive.FileHash(fixture.App.Asar); PatchInstaller.Apply(fixture.Prepare());
    Assert(AsarArchive.FileHash(fixture.App.Asar) == hash, "重复汉化叠加了补丁。");
    File.WriteAllText(Path.Combine(expanded, "symbols-icons/icons/files/code.svg"), "corrupt icon");
    PatchInstaller.Apply(fixture.Prepare());
    using (var bundle = EmbeddedWebBundle.Open(fixture.App.Server))
        Assert(File.ReadAllBytes(Path.Combine(expanded, "symbols-icons/icons/files/code.svg"))
            .SequenceEqual(bundle.Read("symbols-icons/icons/files/code.svg")), "重新应用没有修复损坏的展开资源。");
    var updatedPackage = new TranslationPackage(fixture.Package.Entries.Select(entry => entry with { Translation = "拷贝" }).ToList());
    var updated = PatchBuilder.Prepare(fixture.App, updatedPackage, Path.Combine(fixture.Root, "updated-pack"), fixture.Data);
    PatchInstaller.Apply(updated);
    Assert(updated.Receipt.BundleHash != prepared.Receipt.BundleHash && !Directory.Exists(expanded) &&
        Directory.Exists(ExpandedWebBundle.DirectoryPath(fixture.App, updated.Receipt.BundleHash!)), "更新译文后未切换资源目录或清理旧资源。");
    Assert(AsarArchive.FileHash(fixture.App.Server) == originalServer, "修改了本机服务二进制。");
    File.AppendAllText(fixture.App.Server, "upstream server update");
    var updatedServer = AsarArchive.FileHash(fixture.App.Server);
    var refreshed = fixture.Prepare(); PatchInstaller.Apply(refreshed);
    Assert(refreshed.Receipt.ServerHash == updatedServer && refreshed.Receipt.ServerHash != prepared.Receipt.ServerHash,
        "本机服务单独更新后没有重新绑定中文资源。");
    PatchInstaller.Restore(fixture.App, fixture.Data);
    Assert(AsarArchive.FileHash(fixture.App.Asar) == originalAsar, "恢复没有还原原始资源。");
    Assert(!File.Exists(Path.Combine(fixture.Root, NativeBundleAdapter.ResourceDirectory, "web.zip")), "恢复后残留活动资源包。");
    Assert(!Directory.Exists(expanded), "恢复后残留展开的资源目录。");
    Assert(AsarArchive.FileHash(fixture.App.Server) == updatedServer, "恢复覆盖了更新后的本机服务。");
    using var changedLoader = new Fixture("function upstream(){return ['--new-launch-format'];}");
    var partial = changedLoader.Prepare(); PatchInstaller.Apply(partial);
    using var partialAsar = new AsarArchive(changedLoader.App.Asar);
    Assert(partial.Receipt.BundleHash is null && partial.Receipt.Notices.Count > 0 &&
        partialAsar.ReadText("dist/menu.js").Contains("复制", StringComparison.Ordinal) &&
        partialAsar.ReadText("dist/languageServer.js").Contains("--new-launch-format", StringComparison.Ordinal),
        "新版本启动结构变化时，没有保留原版前端并应用可用的桌面译文。");
    using var unsafeBundle = new Fixture(resourcePath: "../outside.bin");
    var safePartial = unsafeBundle.Prepare(); PatchInstaller.Apply(safePartial);
    using var safeAsar = new AsarArchive(unsafeBundle.App.Asar);
    Assert(safePartial.Receipt.BundleHash is null && safePartial.Receipt.Notices.Count > 0 &&
        safeAsar.ReadText("dist/menu.js").Contains("复制", StringComparison.Ordinal) &&
        !safeAsar.ReadText("dist/languageServer.js").Contains(NativeBundleAdapter.HookMarker, StringComparison.Ordinal),
        "无法安全展开资源时，没有保留原生加载方式并继续应用安全的菜单译文。");
}
static void CheckDisplayValues()
{
    const string code = "const A={createElement:(tag,props,...children)=>({tag,props,children})};const choices=[{value:'Always',label:'Always'},{value:'Never',label:'Never'}];let effects=0;function status(){effects++;return true?'Ready':'Busy';}const options=choices.map(item=>A.createElement('option',{value:item.value},item.label));const state=A.createElement('span',null,status());console.log(JSON.stringify({choices,options,state,effects}));";
    var groups = JavaScriptUi.Extract(code, "web/main.js");
    var dictionary = new Dictionary<string, string> { ["Always"] = "总是", ["Never"] = "从不", ["Ready"] = "就绪", ["Busy"] = "忙碌" };
    var texts = groups.SelectMany(g => g.Texts).ToList(); var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => dictionary[t.Source]);
    using var parsed = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var value = parsed.RootElement;
    Assert(value.GetProperty("choices")[0].GetProperty("label").GetString() == "Always", "修改了配置数据。");
    Assert(value.GetProperty("options")[0].GetProperty("props").GetProperty("value").GetString() == "Always", "修改了选项内部值。");
    Assert(value.GetProperty("options")[0].GetProperty("children")[0].GetString() == "总是", "未汉化实际选项标签。");
    Assert(value.GetProperty("state").GetProperty("children")[0].GetString() == "就绪" && value.GetProperty("effects").GetInt32() == 1, "状态显示或求值次数发生变化。");
}
static void CheckServiceDisplay()
{
    const string code = """
    const UI={createElement:(tag,props,...children)=>typeof tag==='function'?tag(props):({props,children})};
    function Quota({label:caption,remainingFraction:ratio,refreshText:hint,disabled:off}){
      return UI.createElement('row',{label:UI.createElement('span',null,caption),description:hint,ratio});
    }
    function Group({group:payload,sharedModels:names}){
      const exists=payload.buckets&&payload.buckets.length;
      return UI.createElement('section',{title:UI.createElement('span',null,payload.displayName),description:payload.description},
        payload.buckets.map(item=>UI.createElement(Quota,{label:item.displayName,remainingFraction:item.fraction,refreshText:item.description,disabled:false})));
    }
    const data=JSON.parse('{"displayName":"Gemini Models","buckets":[{"displayName":"Weekly Limit Remaining","fraction":1},{"displayName":"Five Hour Limit Remaining","fraction":0.25},{"displayName":"Future Model $& Weekly Limit","fraction":0.92,"description":"You have used some of your weekly limit, it will fully refresh in 6 days, 19 hours."},{"displayName":"Experimental Rolling Limit","fraction":0.42,"description":"A new service phrase."}]}');
    let calls=0;Object.defineProperty(data,'displayName',{enumerable:true,get(){calls++;return 'Gemini Models';}});
    data.description='Models within this group: Claude Opus, Claude Sonnet, GPT-OSS, Future $&';
    const view=Group({group:data});const evaluated=calls;
    function Plan(state){const text=state?.userTier?.upgradeSubscriptionText||'';return UI.createElement('row',{description:text});}
    const account=JSON.parse('{"userTier":{"upgradeSubscriptionText":"You can upgrade to a Google AI Ultra plan to receive higher rate limits."}}');
    var editable='Weekly Limit Remaining';function edit(value){editable=value;}
    function Reused({label:caption,remainingFraction:ratio,refreshText:hint,disabled:off}){caption=editable;return UI.createElement('span',null,caption);}
    const outside=UI.createElement('span',null,editable),node={title:'A node'};
    const unchanged=Quota({label:null,refreshText:node});
    const singular=Quota({label:'Gemini 4 Argon Weekly Limit',refreshText:'You have used some of your weekly limit, it will fully refresh in 1 day, 2 hours and 3 minutes.'});
    const unknown=Quota({label:'Gemini 4 Argon',refreshText:'You have used some of your weekly limit, it will fully refresh in tomorrow.'});
    console.log(JSON.stringify({title:view.props.title.children[0],tooltip:view.props.description,rows:view.children[0].map(row=>({label:row.props.label.children[0],description:row.props.description,fraction:row.props.ratio})),
      evaluated,data,account,plan:Plan(account).props.description,outside:outside.children[0],reused:Reused({}).children[0],nodeUnchanged:unchanged.props.description===node,singular:singular.props.description,unknown:unknown.props}));
    """;
    var translations = new Dictionary<string, string>
    {
        ["Gemini Models"] = "Gemini 模型", ["Claude and GPT models"] = "Claude 和 GPT 模型",
        ["Models within this group: ⟪AGC0⟫"] = "本组包含的模型：⟪AGC0⟫",
        ["Weekly Limit Remaining"] = "本周剩余额度", ["Five Hour Limit Remaining"] = "5 小时剩余额度", ["⟪AGC0⟫ Weekly Limit"] = "⟪AGC0⟫ 每周额度",
        ["You have used some of your weekly limit, it will fully refresh in ⟪AGC0⟫."] = "你已使用部分每周额度，将在 ⟪AGC0⟫后完全恢复。",
        ["You have used some of your 5-hour limit, it will fully refresh in ⟪AGC0⟫."] = "5 小时额度已使用部分，将在 ⟪AGC0⟫后完全重置。",
        ["You have used some of your daily limit, it will fully refresh in ⟪AGC0⟫."] = "每日额度已使用部分，将在 ⟪AGC0⟫后完全重置。",
        ["You have reached your 5-hour limit, it will fully refresh in ⟪AGC0⟫."] = "5 小时额度已用尽，将在 ⟪AGC0⟫后完全重置。",
        ["You have reached your weekly limit, it will fully refresh in ⟪AGC0⟫."] = "本周额度已用尽，将在 ⟪AGC0⟫后完全重置。",
        ["You have reached your daily limit, it will fully refresh in ⟪AGC0⟫."] = "每日额度已用尽，将在 ⟪AGC0⟫后完全重置。",
        ["You can upgrade to a ⟪AGC0⟫ plan to receive higher rate limits."] = "升级至 ⟪AGC0⟫ 套餐可获得更高的使用额度。",
        ["You can upgrade to a higher ⟪AGC0⟫ plan to receive the highest rate limits."] = "升级至更高等级的 ⟪AGC0⟫ 套餐可获得最高的使用额度。",
        ["You are subscribed to the best Google AI plan."] = "你已订阅最高级别的 Google AI 套餐。",
        ["⟪AGC0⟫ day"] = "⟪AGC0⟫ 天", ["⟪AGC0⟫ days"] = "⟪AGC0⟫ 天", ["⟪AGC0⟫ hour"] = "⟪AGC0⟫ 小时", ["⟪AGC0⟫ hours"] = "⟪AGC0⟫ 小时",
        ["⟪AGC0⟫ minute"] = "⟪AGC0⟫ 分钟", ["⟪AGC0⟫ minutes"] = "⟪AGC0⟫ 分钟", ["⟪AGC0⟫ second"] = "⟪AGC0⟫ 秒", ["⟪AGC0⟫ seconds"] = "⟪AGC0⟫ 秒"
    };
    var texts = JavaScriptUi.Extract(code, "web/future-build.js").SelectMany(g => g.Texts).ToList();
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var value = result.RootElement; var rows = value.GetProperty("rows");
    Assert(value.GetProperty("title").GetString() == "Gemini 模型" && rows[0].GetProperty("label").GetString() == "本周剩余额度" && rows[1].GetProperty("label").GetString() == "5 小时剩余额度", "服务下发的配额显示名称没有汉化。");
    Assert(value.GetProperty("tooltip").GetString() == "本组包含的模型：Claude Opus, Claude Sonnet, GPT-OSS, Future $&" && value.GetProperty("data").GetProperty("description").GetString()!.StartsWith("Models within this group:"), "悬浮说明未汉化，或改动了模型列表及原始说明。");
    Assert(rows[2].GetProperty("label").GetString() == "Future Model $& 每周额度" && rows[2].GetProperty("description").GetString() == "你已使用部分每周额度，将在 6 天 19 小时后完全恢复。", "型号内容或倒计时单位处理错误。");
    Assert(value.GetProperty("singular").GetString() == "你已使用部分每周额度，将在 1 天 2 小时 3 分钟后完全恢复。" && value.GetProperty("plan").GetString() == "升级至 Google AI Ultra 套餐可获得更高的使用额度。", "单复数时长或套餐名称处理错误。");
    Assert(value.GetProperty("evaluated").GetInt32() == 1 && value.GetProperty("data").GetProperty("displayName").GetString() == "Gemini Models" && rows[2].GetProperty("fraction").GetDouble() == 0.92 && value.GetProperty("account").GetProperty("userTier").GetProperty("upgradeSubscriptionText").GetString()!.StartsWith("You can upgrade"), "显示汉化改变了接口数据、求值次数或配额数值。");
    Assert(value.GetProperty("outside").GetString() == "Weekly Limit Remaining" && value.GetProperty("reused").GetString() == "Weekly Limit Remaining" && value.GetProperty("nodeUnchanged").GetBoolean() && rows[3].GetProperty("description").GetString() == "A new service phrase." && value.GetProperty("unknown").GetProperty("label").GetProperty("children")[0].GetString() == "Gemini 4 Argon" && value.GetProperty("unknown").GetProperty("description").GetString()!.EndsWith("tomorrow."), "误改用户内容、重新赋值的参数、模型名、非字符串节点或未知文案。");
}
static void CheckProjectDisplay()
{
    const string code = """
    const UI={createElement:(tag,props,...children)=>({props,children})};let events=0,order=[];
    const handlers={create:()=>++events};const create=handlers.create;
    const menu=[{label:'Create Project',id:'createProject',onClick:create},{label:'New Project',id:'newProject',onClick:handlers.create},{label:'Quick Start',id:'quickStart',onSelect:handlers.create}];
    function selector(outside,project){let caption=false;caption=caption?'Select Workspace':'Select Project';caption=outside?'No Project':project?.name??caption;const noun=outside?'projects':'workspaces';return UI.createElement('section',null,UI.createElement('button',{title:`Select project, current: ${caption}`},caption),UI.createElement('div',null,'No ',noun,' found'));}
    function unsafe(outside,project){let caption;caption=outside?'No Project':project?.name??'';const route=caption;return {route,compare:caption==='No Project',view:UI.createElement('span',null,caption)};}
    const userProject={name:'No Project',id:'user-project'};
    const none=selector(true),named=selector(false,userProject),defaultView=selector(false),raw=unsafe(true);
    function noun(){order.push(1);return 'projects';}function suffix(){order.push(2);return ' found';}
    const empty=UI.createElement('div',null,'No ',noun(),suffix());
    let effects=0;function count(){effects++;return 2;}const modes=UI.createElement('span',null,`${count()} active mode${++effects>1?'s':''}`);
    const terms={lowercase:'project'},resources=true;const settings=UI.createElement('span',null,`Manage ${terms.lowercase} ${resources?'resources':'folders'}, agent settings, and permissions.`);
    for(const item of menu)(item.onClick??item.onSelect)();
    const command={id:'fork',type:'action',label:'Fork',items:['Fork']};
    menu.push({id:command.id,type:'submenu',label:'Fork',items:command.items});
    console.log(JSON.stringify({menu,command,events,order,none,named,defaultView,userProject,raw,empty,modes,effects,settings,terms}));
    """;
    var translations = new Dictionary<string, string>
    {
        ["Create Project"] = "新建项目", ["New Project"] = "新建项目", ["Quick Start"] = "快速开始", ["No Project"] = "无项目", ["Fork"] = "分叉",
        ["Select Project"] = "选择项目", ["Select Workspace"] = "选择工作区", ["Select project, current: ⟪AGC0⟫"] = "选择项目，当前：⟪AGC0⟫",
        ["No projects found"] = "未找到项目", ["No workspaces found"] = "未找到工作区",
        ["⟪AGC0⟫ active mode⟪AGC1⟫"] = "⟪AGC0⟫ 个启用模式⟪AGC1⟫",
        ["project"] = "项目", ["resources"] = "资源", ["folders"] = "文件夹",
        ["Manage ⟪AGC0⟫ ⟪AGC1⟫, agent settings, and permissions."] = "管理⟪AGC0⟫的⟪AGC1⟫、智能体设置和权限。"
    };
    var texts = JavaScriptUi.Extract(code, "web/project-selector.js").SelectMany(g => g.Texts).ToList();
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var value = result.RootElement;
    Assert(value.GetProperty("none").GetProperty("children")[0].GetProperty("children")[0].GetString() == "无项目" && value.GetProperty("defaultView").GetProperty("children")[0].GetProperty("children")[0].GetString() == "选择项目", "包含动态项目名的默认标题未汉化。");
    Assert(value.GetProperty("named").GetProperty("children")[0].GetProperty("children")[0].GetString() == "No Project" && value.GetProperty("userProject").GetProperty("name").GetString() == "No Project" && value.GetProperty("raw").GetProperty("route").GetString() == "No Project" && value.GetProperty("raw").GetProperty("compare").GetBoolean(), "用户项目名或业务比较被默认文案汉化影响。");
    Assert(value.GetProperty("none").GetProperty("children")[1].GetProperty("children")[0].GetString() == "未找到项目" && value.GetProperty("empty").GetProperty("children")[0].GetString() == "未找到项目" && value.GetProperty("order").EnumerateArray().Select(e => e.GetInt32()).SequenceEqual([1, 2]), "空状态出现片段残留，或改变了原有求值顺序和次数。");
    Assert(value.GetProperty("menu")[0].GetProperty("label").GetString() == "新建项目" && value.GetProperty("menu")[2].GetProperty("label").GetString() == "快速开始" && value.GetProperty("menu")[2].GetProperty("id").GetString() == "quickStart" && value.GetProperty("events").GetInt32() == 3, "菜单函数引用没有汉化，或改变了内部 ID 和操作事件。");
    var submenu = value.GetProperty("menu")[3];
    Assert(submenu.GetProperty("label").GetString() == "分叉" && submenu.GetProperty("id").GetString() == "fork" &&
        submenu.GetProperty("items")[0].GetString() == "Fork" && value.GetProperty("command").GetProperty("label").GetString() == "Fork",
        "对话子菜单没有汉化，或改动了内部命令和子菜单项。");
    Assert(value.GetProperty("modes").GetProperty("children")[0].GetString() == "2 个启用模式" && value.GetProperty("effects").GetInt32() == 2 && value.GetProperty("settings").GetProperty("children")[0].GetString() == "管理项目的资源、智能体设置和权限。" && value.GetProperty("terms").GetProperty("lowercase").GetString() == "project", "模板中残留英文单复数词尾或固定名词，或修改了求值及原始术语数据。");
}
static void CheckSettingOptions()
{
    const string code = """
    const UI={createElement:(tag,props,...children)=>({props,children}),useMemo:f=>f()};
    const presets={windows:{normal:{displayName:'Default',shortDescription:'Requires review.',longDescription:'All terminal commands require review.'},machine:{displayName:'Full machine',shortDescription:'Can access all files.',longDescription:'Read and write any file.'}}};
    let resolverCalls=0,descriptionCalls=0,tooltipCalls=0,selected='normal';const externalName='Server added choice';
    function Dropdown({value,options,displayResolver,onSelect,resolveOptionToDescription,getOptionTooltip}){
      const mapping=new Map(options.map(key=>[displayResolver(key),key]));
      return UI.createElement('section',{onValueChange:key=>onSelect(mapping.get(key))},UI.createElement('span',null,value),options.map(key=>{
        const label=displayResolver(key);let item=key;item=resolveOptionToDescription?.(key);
        return UI.createElement('option',{value:label,subtitle:item,tooltipText:getOptionTooltip?.(key)},key==='normal'?`${label} (disabled by admin)`:label);
      }));
    }
    const options={value:'Full machine',options:['normal','machine','future'],displayResolver:key=>{resolverCalls++;return presets.windows[key]?.displayName??externalName;},
      resolveOptionToDescription:key=>{descriptionCalls++;return presets.windows[key]?.shortDescription;},getOptionTooltip:key=>{tooltipCalls++;return key==='normal'?'Disabled by organization policy':undefined;},onSelect:key=>{selected=key;}};
    const view=Dropdown(options);view.props.onValueChange('Full machine');
    const detail=UI.useMemo(()=>presets.windows[selected]?.longDescription??'');const explanation=UI.createElement('span',null,detail);
    console.log(JSON.stringify({view,explanation,selected,options,presets,resolverCalls,descriptionCalls,tooltipCalls}));
    """;
    var translations = new Dictionary<string, string>
    {
        ["Default"] = "默认", ["Full machine"] = "整机访问", ["Requires review."] = "需要审核。", ["Can access all files."] = "可访问所有文件。",
        ["All terminal commands require review."] = "所有终端命令都需要审核。", ["Read and write any file."] = "可读写任何文件。", ["Disabled by organization policy"] = "组织策略已禁用",
        ["⟪AGC0⟫ (disabled by admin)"] = "⟪AGC0⟫（管理员已禁用）"
    };
    var texts = JavaScriptUi.Extract(code, "web/settings.js").SelectMany(g => g.Texts).ToList();
    var map = texts.Where(t => translations.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var value = result.RootElement;
    var view = value.GetProperty("view"); var choices = view.GetProperty("children")[1];
    Assert(view.GetProperty("children")[0].GetProperty("children")[0].GetString() == "整机访问" && choices[0].GetProperty("children")[0].GetString() == "默认（管理员已禁用）" && choices[1].GetProperty("props").GetProperty("subtitle").GetString() == "可访问所有文件。", "已选值、选项名称或说明未显示中文。");
    Assert(choices[1].GetProperty("props").GetProperty("value").GetString() == "Full machine" && value.GetProperty("selected").GetString() == "machine" && value.GetProperty("options").GetProperty("value").GetString() == "Full machine" && value.GetProperty("presets").GetProperty("windows").GetProperty("normal").GetProperty("displayName").GetString() == "Default", "汉化改变了选项映射、权限回调或原始配置。");
    Assert(value.GetProperty("explanation").GetProperty("children")[0].GetString() == "可读写任何文件。" && choices[0].GetProperty("props").GetProperty("tooltipText").GetString() == "组织策略已禁用" && choices[2].GetProperty("children")[0].GetString() == "Server added choice", "长说明或禁用原因未汉化，或错误改动未知新选项。");
    Assert(value.GetProperty("resolverCalls").GetInt32() == 6 && value.GetProperty("descriptionCalls").GetInt32() == 3 && value.GetProperty("tooltipCalls").GetInt32() == 3, "显示转换改变了解析函数的调用次数。");
}
static void CheckRecovery()
{
    using var fixture = new Fixture(); var original = AsarArchive.FileHash(fixture.App.Asar);
    var originalBytes = File.ReadAllBytes(fixture.App.Asar);
    var prepared = fixture.Prepare();
    using (var locked = new FileStream(fixture.App.Executable, FileMode.Open, FileAccess.Read, FileShare.Read)) Reject(() => PatchInstaller.Apply(prepared));
    Assert(AsarArchive.FileHash(fixture.App.Asar) == original, "第二个文件失败后未恢复第一个文件。");
    Assert(!Directory.Exists(ExpandedWebBundle.DirectoryPath(fixture.App, prepared.Receipt.BundleHash!)), "失败回滚后残留本次展开的资源。");
    PatchInstaller.Apply(fixture.Prepare());
    File.WriteAllBytes(fixture.App.Asar, originalBytes.Concat("upstream update"u8.ToArray()).ToArray());
    var changed = AsarArchive.FileHash(fixture.App.Asar);
    Reject(() => PatchInstaller.Restore(fixture.App, fixture.Data));
    Assert(AsarArchive.FileHash(fixture.App.Asar) == changed, "旧备份覆盖了更新后的文件。");
    PatchInstaller.Apply(fixture.Prepare());
    Assert(PatchInstaller.FindApplied(fixture.App, fixture.Data) is not null, "更新后残留的自有中文包阻止了重新汉化。");
    PatchInstaller.Restore(fixture.App, fixture.Data);
    Assert(AsarArchive.FileHash(fixture.App.Asar) == changed, "重新汉化后恢复到了旧版原件。");
}
static void CheckUiConfiguration()
{
    const string code = "var A={createElement:(tag,props,...children)=>({props,children})};var command={id:'Copy',label:'Copy',keybindings:{key:'c'}};var setting={isProviderSetting:true,settingType:'switch',screen:'General',label:'Default',description:'Refresh GitHub token'};var editable='Copy';function edit(value){editable=value;}function build(){var terms=()=>({plural:'Projects'});var {plural}=terms();return ()=>A.createElement('div',{text:command.label,tooltipText:'Copy'},plural,editable);}console.log(JSON.stringify({command,setting,view:build()()}));";
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var labels = new Dictionary<string, string> { ["Copy"] = "复制", ["Default"] = "默认", ["Refresh GitHub token"] = "刷新 GitHub token", ["Projects"] = "项目" };
    var map = texts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => labels[t.Source]);
    using var result = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var json = result.RootElement;
    Assert(json.GetProperty("command").GetProperty("id").GetString() == "Copy" && json.GetProperty("command").GetProperty("keybindings").GetProperty("key").GetString() == "c", "汉化改变了命令身份或快捷键。");
    Assert(json.GetProperty("setting").GetProperty("screen").GetString() == "General" && json.GetProperty("setting").GetProperty("label").GetString() == "默认", "设置显示标签和内部页面身份未分离。");
    Assert(json.GetProperty("view").GetProperty("props").GetProperty("text").GetString() == "复制" && json.GetProperty("view").GetProperty("children")[0].GetString() == "项目", "跨作用域和解构后的真实标签没有显示中文。");
    Assert(json.GetProperty("view").GetProperty("children")[1].GetString() == "Copy", "误翻译了有写入来源的可编辑内容。");
    const string screenCode = "const A={useMemo:f=>f(),createElement:(tag,props,...children)=>({props,children})};const screens=['General','Models'];const visible=A.useMemo(()=>screens.filter(s=>s!=='Models'),[]);const nav=visible.map(screen=>A.createElement('button',{onClick:()=>screen},screen));console.log(JSON.stringify({screens,nav:nav.map(n=>({label:n.children[0],target:n.props.onClick()}))}));";
    var screenTexts = JavaScriptUi.Extract(screenCode, "web/main.js").SelectMany(g => g.Texts).ToList();
    var screenMap = screenTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => t.Source == "General" ? "常规" : "模型");
    using var navigation = JsonDocument.Parse(Node(JavaScriptUi.Apply(screenCode, screenTexts, screenMap)));
    Assert(navigation.RootElement.GetProperty("screens")[0].GetString() == "General" && navigation.RootElement.GetProperty("nav")[0].GetProperty("target").GetString() == "General" &&
        navigation.RootElement.GetProperty("nav")[0].GetProperty("label").GetString() == "常规", "筛选与缓存后的设置导航改变了路由身份，或没有汉化显示标签。");
    const string registryCode = "const screens=[{screen:'General'},{screen:'App',label:'Application'}];const labels=new Map(screens.filter(s=>s.label!==undefined).map(s=>[s.screen,s.label]));var name=()=>0;name=true?'Projects':'Workspaces';var caption=true?`${name} (Archived)`:name;name=()=>1;const header={title:caption,headerActions:()=>0};console.log(JSON.stringify({screens,caption,title:header.title,label:labels.get('General')}));";
    var registryTexts = JavaScriptUi.Extract(registryCode, "web/main.js").SelectMany(g => g.Texts).ToList();
    var registryMap = registryTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => t.Source switch
        { "General" => "常规", "Application" => "应用", "Projects (Archived)" => "项目（已归档）", "Workspaces (Archived)" => "工作区（已归档）", "Projects" => "项目", "Workspaces" => "工作区", _ => throw new Exception(t.Source) });
    using var registry = JsonDocument.Parse(Node(JavaScriptUi.Apply(registryCode, registryTexts, registryMap)));
    Assert(registry.RootElement.GetProperty("screens")[0].GetProperty("screen").GetString() == "General" && registry.RootElement.GetProperty("label").GetString() == "常规", "补充显示标签改变了设置路由，或标签映射没有生效。");
    Assert(registry.RootElement.GetProperty("caption").GetString() == "Projects (Archived)" && registry.RootElement.GetProperty("title").GetString() == "项目（已归档）", "复用变量后的分组标题改变了上游状态，或没有显示中文。");
    const string optionCode = "const setting={isProviderSetting:true,settingType:'select',label:'Policy',resolveOptionToString:choice=>{switch(choice){case 1:return 'Always Ask';default:return 'Never';}}};function placeholder({inputPlaceholder:custom,supportsWorkflows:enabled}){return custom?custom:'Ask anything'+(enabled?', / for actions':'');}console.log(JSON.stringify({choice:1,label:setting.resolveOptionToString(1),defaultInput:placeholder({supportsWorkflows:true}),customInput:placeholder({inputPlaceholder:'Ask anything'})}));";
    var optionTexts = JavaScriptUi.Extract(optionCode, "web/main.js").SelectMany(g => g.Texts).ToList();
    var optionLabels = new Dictionary<string, string> { ["Policy"] = "策略", ["Always Ask"] = "始终询问", ["Never"] = "从不", ["Ask anything"] = "想问什么都可以", [", / for actions"] = "，输入 / 执行操作" };
    var optionMap = optionTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => optionLabels[t.Source]);
    using var options = JsonDocument.Parse(Node(JavaScriptUi.Apply(optionCode, optionTexts, optionMap)));
    Assert(options.RootElement.GetProperty("choice").GetInt32() == 1 && options.RootElement.GetProperty("label").GetString() == "始终询问", "选项显示格式化改变了内部策略值。");
    Assert(options.RootElement.GetProperty("defaultInput").GetString() == "想问什么都可以，输入 / 执行操作" && options.RootElement.GetProperty("customInput").GetString() == "Ask anything", "默认占位提示与用户自定义内容未分离。");
}
static void CheckMissingUi()
{
    const string code = """
    const UI={useMemo:f=>f(),createElement:(tag,props,...children)=>({props,children})};
    const screens=[{screen:'General'},{screen:'App',label:'Application'}];
    const names=new Map([...screens.filter(s=>s.label!==undefined).map(s=>[s.screen,s.label]),['Feedback','Give Feedback']]);
    const sections=new Map([['General',{sections:[{title:'Execution',settings:['queueStrategy']}]}]]);
    const headers=sections.get('General').sections.map(section=>UI.createElement('heading',{title:section.title},section.settings.length));
    let calls=0;function Environment(selected){const label=UI.useMemo(()=>{calls++;switch(selected.type){case 'local':return 'Local';default:return selected.name;}},[selected]);
      const description=selected.node?UI.createElement('span',null,''): 'Controls the actions the agent can take.';
      return UI.createElement('div',{description},label);}
    const resolver=n=>{switch(n){case 2:return 'Strong';default:return 'Default'}};
    function Toggle({options,onSelect,resolveOptionToLabel}){const rows=UI.useMemo(()=>options.map(value=>{const label=resolveOptionToLabel?resolveOptionToLabel(value):String(value);return{value:String(value),label:label};}),[options,resolveOptionToLabel]);return UI.createElement('button',{onClick:()=>onSelect(options.find(value=>String(value)===rows[0].value))},rows[0].label);}
    const config={settingKey:'contrast',label:'Contrast',options:[2,1],resolveOptionToString:resolver};let selected=0;
    const contrast=Toggle({options:config.options,onSelect:value=>selected=value,resolveOptionToLabel:config.resolveOptionToString});contrast.props.onClick();
    const schema={ContextScopeItemSchema:{}};const create=(type,value)=>value;
    class Item{constructor(scope,extra,unused,description){this.scope=scope;this.description=description;}}
    function Command(entry){return new Item(create(schema.ContextScopeItemSchema,{scopeItem:{case:'slashCommand',value:{info:entry.info}}}),[],undefined,entry.description);}
    const system={info:{name:'goal',type:1},description:'Run until the specified goal is completely finished.'};
    const custom={info:{name:'my-goal',type:2},description:system.description};
    const builtin=Command(system),user=Command(custom);
    const local=Environment({type:'local'}),named=Environment({type:'custom',name:'Local'});
    const formatEnvironment=(environment,available=[])=>{switch(environment.type){case 'sot':return 'Local';case 'copy':return 'New Worktree';case 'environment':return environment.name;default:return 'Unknown Environment';}};
    function EnvironmentSelector(environment){return UI.createElement('span',null,formatEnvironment(environment,[]));}
    const builtinEnvironment=EnvironmentSelector({type:'sot'}),customEnvironment=EnvironmentSelector({type:'environment',name:'Local'});
    const worktree=UI.createElement('selector',{disabledWorktreeSubtitle:'Worktrees are available for Git repositories'});
    function Plan(state){return UI.createElement('span',null,state.userTier.upgradeSubscriptionText);}
    const account={userTier:{upgradeSubscriptionText:'You can upgrade to a higher Google AI Ultra plan to receive the highest rate limits.'}};
    console.log(JSON.stringify({screens,names:[...names],sections:[...sections],headers,sectionLookup:!!sections.get('General').sections.find(section=>section.title==='Execution'),local,named,calls,builtinEnvironment,customEnvironment,rawEnvironment:formatEnvironment({type:'sot'}),contrast,selected,rawResolver:resolver(2),builtin,user,system,worktree,account,plan:Plan(account)}));
    """;
    var translations = new Dictionary<string, string>
    {
        ["General"] = "常规", ["Application"] = "应用", ["Give Feedback"] = "反馈意见", ["Execution"] = "执行",
        ["Local"] = "本地", ["Controls the actions the agent can take."] = "控制智能体可以执行的操作。",
        ["Contrast"] = "对比度", ["Strong"] = "增强", ["Default"] = "默认",
        ["Run until the specified goal is completely finished."] = "持续执行，直到指定目标全部完成。",
        ["Worktrees are available for Git repositories"] = "Git 仓库支持使用工作树",
        ["You can upgrade to a higher ⟪AGC0⟫ plan to receive the highest rate limits."] = "升级至更高等级的 ⟪AGC0⟫ 套餐可获得最高使用额度。"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.Where(t => translations.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => translations[t.Source]);
    using var parsed = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var result = parsed.RootElement;
    Assert(result.GetProperty("screens")[0].GetProperty("screen").GetString() == "General" &&
        result.GetProperty("names")[0][1].GetString() == "常规" && result.GetProperty("names")[2][1].GetString() == "反馈意见", "展开映射后的侧栏漏翻，或路由身份被改动。");
    Assert(result.GetProperty("sections")[0][0].GetString() == "General" && result.GetProperty("sections")[0][1].GetProperty("sections")[0].GetProperty("title").GetString() == "Execution" &&
        result.GetProperty("headers")[0].GetProperty("props").GetProperty("title").GetString() == "执行" && result.GetProperty("sectionLookup").GetBoolean(), "设置分组标题未汉化，或分组查找身份被修改。");
    Assert(result.GetProperty("local").GetProperty("children")[0].GetString() == "本地" &&
        result.GetProperty("local").GetProperty("props").GetProperty("description").GetString() == "控制智能体可以执行的操作。" &&
        result.GetProperty("named").GetProperty("children")[0].GetString() == "Local" && result.GetProperty("calls").GetInt32() == 2, "缓存分支文案漏翻，或用户环境名称、求值次数被改动。");
    Assert(result.GetProperty("contrast").GetProperty("children")[0].GetString() == "增强" && result.GetProperty("selected").GetInt32() == 2 && result.GetProperty("rawResolver").GetString() == "Strong", "对比度选项漏翻，或内部选项映射被改动。");
    Assert(result.GetProperty("builtinEnvironment").GetProperty("children")[0].GetString() == "本地" &&
        result.GetProperty("customEnvironment").GetProperty("children")[0].GetString() == "Local" && result.GetProperty("rawEnvironment").GetString() == "Local", "环境格式化路径漏翻，或自定义名称、原始格式化函数被修改。");
    Assert(result.GetProperty("builtin").GetProperty("description").GetString() == translations["Run until the specified goal is completely finished."] &&
        result.GetProperty("user").GetProperty("description").GetString() == result.GetProperty("system").GetProperty("description").GetString() &&
        result.GetProperty("builtin").GetProperty("scope").GetProperty("scopeItem").GetProperty("value").GetProperty("info").GetProperty("name").GetString() == "goal", "系统命令说明未汉化，或自定义技能内容、命令身份被改动。");
    Assert(result.GetProperty("worktree").GetProperty("props").GetProperty("disabledWorktreeSubtitle").GetString() == "Git 仓库支持使用工作树" &&
        result.GetProperty("plan").GetProperty("children")[0].GetString() == "升级至更高等级的 Google AI Ultra 套餐可获得最高使用额度。" &&
        result.GetProperty("account").GetProperty("userTier").GetProperty("upgradeSubscriptionText").GetString()!.StartsWith("You can upgrade"), "工作树提示或新套餐说明未汉化，或接口原始数据被改动。");

    const string voiceHint = "const UI={createElement:(tag,props,...children)=>({props,children})};let clicks=0;const raw='later.';const view=UI.createElement('div',null,'You can change this in',' ',UI.createElement('button',{onClick:()=>++clicks},'Settings'),' ','later.');view.children[2].props.onClick();console.log(JSON.stringify({view,raw,clicks}));";
    var hintTranslations = new Dictionary<string, string> { ["You can change this in"] = "您可以稍后在", ["Settings"] = "设置", ["later."] = "中更改。" };
    var hintTexts = JavaScriptUi.Extract(voiceHint, "web/main.js").SelectMany(g => g.Texts).ToList();
    using var hint = JsonDocument.Parse(Node(JavaScriptUi.Apply(voiceHint, hintTexts,
        hintTexts.ToDictionary(t => t.Key, t => hintTranslations[t.Source]))));
    var hintChildren = hint.RootElement.GetProperty("view").GetProperty("children");
    Assert(hintChildren[0].GetString() == "您可以稍后在" && hintChildren[2].GetProperty("children")[0].GetString() == "设置" &&
        hintChildren[4].GetString() == "中更改。" && hint.RootElement.GetProperty("raw").GetString() == "later." &&
        hint.RootElement.GetProperty("clicks").GetInt32() == 1, "音色提示的小写句尾漏翻，或非界面字符串、设置按钮回调被改动。");
}
static void CheckUpdatedUi()
{
    const string code = """
    const UI={createElement:(tag,props,...children)=>({props,children})};
    function placeholder({isSubagent:a,activeAgentScript:b,supportsWorkflows:c}){return a?'Message subagent, @ to mention'+(c?', / for actions':''):b?.inputPlaceholder||'Ask anything, @ to mention'+(c?', / for actions':'');}
    let counted=0;const nextCount=()=>++counted;const rows=[];
    rows.push({type:'show-more',id:'show-more-project',label:true?`See all (${nextCount()})`:'See less',groupId:'project',isIndented:true});
    const userRow={type:'row',id:'user-row',label:'See less',groupId:'project',isIndented:true};
    let formatted=0;const formatEnvironment=(a,b,c=[])=>{formatted++;switch(a.type){case 'sot':return 'Local Checkout';case 'copy':return 'New Worktree';case 'environment':return a.name;case 'cloud':return 'Cloud';default:return 'Unknown Environment';}};
    function selector(environment){return UI.createElement('span',null,formatEnvironment(environment,[]));}
    const local=selector({type:'sot'}),cloud=selector({type:'cloud'}),custom=selector({type:'environment',name:'Local Checkout'}),raw=formatEnvironment({type:'sot'},[]);
    let selected=0;
    function projectChoice(kind,project){var title=(()=>{selected++;switch(kind){case 'magicWorkspace':return 'New Workspace';case 'standalone':return 'No Project';case 'project':return project.name;default:return 'Select Project';}})();return UI.createElement('button',{'aria-label':`Select project, current: ${title}`},title);}
    function locationChoice(location,machine,environments){var name=machine.name??'This Computer',label=location.kind==='cloud'?environments.find(e=>e.id===location.id):undefined,current=label??environments[0];label=location.kind==='local'?name:label&&label.id!=='default'?label.name:'Remote';return UI.createElement('section',null,UI.createElement('button',{'aria-label':`Where the agent runs, current: ${label}`},label),UI.createElement('span',null,name));}
    function businessChoice(){var title=(()=>{return 'No Project';})();return {title,isStandalone:title==='No Project',view:UI.createElement('span',null,title)};}
    const projectChoices=[projectChoice('standalone'),projectChoice('magicWorkspace'),projectChoice('project',{name:'No Project'})];
    const locationChoices=[locationChoice({kind:'local'},{},[]),locationChoice({kind:'local'},{name:'This Computer'},[]),locationChoice({kind:'cloud',id:'default'},{},[{id:'default',name:'Remote'}]),locationChoice({kind:'cloud',id:'custom'},{},[{id:'custom',name:'Remote'}])];
    console.log(JSON.stringify({rows,userRow,counted,local,cloud,custom,raw,formatted,projectChoices,locationChoices,selected,business:businessChoice(),input:placeholder({supportsWorkflows:true}),subagent:placeholder({isSubagent:true}),customInput:placeholder({activeAgentScript:{inputPlaceholder:'Ask anything, @ to mention'}})}));
    """;
    var labels = new Dictionary<string, string>
    {
        ["Ask anything, @ to mention"] = "想问什么都可以，输入 @ 提及", ["Message subagent, @ to mention"] = "向子智能体发送消息，输入 @ 提及",
        [", / for actions"] = "，输入 / 执行操作", ["See all (⟪AGC0⟫)"] = "查看全部（⟪AGC0⟫）", ["See less"] = "收起",
        ["Local Checkout"] = "本地检出", ["Cloud"] = "云端", ["No Project"] = "无项目", ["New Workspace"] = "新建工作区",
        ["This Computer"] = "此计算机", ["Remote"] = "远程"
    };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.Where(t => labels.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => labels[t.Source]);
    using var document = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var result = document.RootElement;
    Assert(result.GetProperty("input").GetString() == "想问什么都可以，输入 @ 提及，输入 / 执行操作" &&
        result.GetProperty("subagent").GetString() == "向子智能体发送消息，输入 @ 提及" &&
        result.GetProperty("customInput").GetString() == "Ask anything, @ to mention", "新版输入框提示漏翻，或自定义提示被改动。");
    Assert(result.GetProperty("rows")[0].GetProperty("label").GetString() == "查看全部（1）" && result.GetProperty("counted").GetInt32() == 1 &&
        result.GetProperty("rows")[0].GetProperty("type").GetString() == "show-more" && result.GetProperty("rows")[0].GetProperty("groupId").GetString() == "project" &&
        result.GetProperty("userRow").GetProperty("label").GetString() == "See less", "侧栏分页漏翻，或分组身份、动态求值、用户行被改动。");
    Assert(result.GetProperty("local").GetProperty("children")[0].GetString() == "本地检出" && result.GetProperty("cloud").GetProperty("children")[0].GetString() == "云端" &&
        result.GetProperty("custom").GetProperty("children")[0].GetString() == "Local Checkout" && result.GetProperty("raw").GetString() == "Local Checkout" &&
        result.GetProperty("formatted").GetInt32() == 4, "新版环境标签漏翻，或原始格式化结果、自定义名称和求值次数被改动。");
    var projects = result.GetProperty("projectChoices"); var locations = result.GetProperty("locationChoices");
    Assert(projects[0].GetProperty("children")[0].GetString() == "无项目" && projects[1].GetProperty("children")[0].GetString() == "新建工作区" &&
        projects[2].GetProperty("children")[0].GetString() == "No Project" && result.GetProperty("selected").GetInt32() == 3,
        "立即调用函数生成的默认项目名漏翻，或用户项目名、函数求值次数被改动。");
    Assert(locations[0].GetProperty("children")[0].GetProperty("children")[0].GetString() == "此计算机" &&
        locations[0].GetProperty("children")[1].GetProperty("children")[0].GetString() == "此计算机" &&
        locations[1].GetProperty("children")[0].GetProperty("children")[0].GetString() == "This Computer" &&
        locations[2].GetProperty("children")[0].GetProperty("children")[0].GetString() == "远程" &&
        locations[3].GetProperty("children")[0].GetProperty("children")[0].GetString() == "Remote",
        "运行位置的默认名漏翻，或用户机器、环境名称被改动。");
    Assert(result.GetProperty("business").GetProperty("title").GetString() == "No Project" && result.GetProperty("business").GetProperty("isStandalone").GetBoolean(),
        "参与业务判断的立即调用函数返回值被改动。");

    const string coordinator = """
    const UI={createElement:(tag,props,...children)=>({props,children}),jsx:(tag,props)=>({props})};
    let edits=0;const view=UI.createElement('textarea',{'data-testid':'coordinator-goal-input',placeholder:'What should this coordinator accomplish?','aria-label':'Coordinator goal',value:'Keep this user text',defaultValue:'Keep this default text',onChange:()=>++edits},'Keep this body');
    const jsxView=UI.jsx('textarea',{'data-testid':'coordinator-goal-input',placeholder:'What should this coordinator accomplish?','aria-label':'Coordinator goal',children:'Keep this JSX value'});
    const other=UI.createElement('textarea',{placeholder:'What should this coordinator accomplish?','aria-label':'Coordinator goal'},'Keep this body');
    const code=UI.createElement('pre',null,UI.createElement('textarea',{'data-testid':'coordinator-goal-input',placeholder:'What should this coordinator accomplish?','aria-label':'Coordinator goal'}));
    view.props.onChange();console.log(JSON.stringify({view,jsxView,other,code,edits}));
    """;
    var coordinatorLabels = new Dictionary<string, string>
    {
        ["What should this coordinator accomplish?"] = "这个协调器需要完成什么目标？", ["Coordinator goal"] = "协调器目标"
    };
    var coordinatorTexts = JavaScriptUi.Extract(coordinator, "web/main.js").SelectMany(g => g.Texts).ToList();
    Assert(coordinatorTexts.Count == 4, "协调器显示属性提取范围不正确。");
    using var coordinatorResult = JsonDocument.Parse(Node(JavaScriptUi.Apply(coordinator, coordinatorTexts,
        coordinatorTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => coordinatorLabels[t.Source]))));
    var coordinatorView = coordinatorResult.RootElement.GetProperty("view");
    Assert(coordinatorView.GetProperty("props").GetProperty("placeholder").GetString() == "这个协调器需要完成什么目标？" &&
        coordinatorView.GetProperty("props").GetProperty("aria-label").GetString() == "协调器目标" &&
        coordinatorResult.RootElement.GetProperty("jsxView").GetProperty("props").GetProperty("aria-label").GetString() == "协调器目标",
        "协调器文本框的提示或无障碍标签未汉化。");
    Assert(coordinatorView.GetProperty("props").GetProperty("value").GetString() == "Keep this user text" &&
        coordinatorView.GetProperty("props").GetProperty("defaultValue").GetString() == "Keep this default text" &&
        coordinatorView.GetProperty("children")[0].GetString() == "Keep this body" &&
        coordinatorResult.RootElement.GetProperty("jsxView").GetProperty("props").GetProperty("children").GetString() == "Keep this JSX value" &&
        coordinatorResult.RootElement.GetProperty("edits").GetInt32() == 1 &&
        coordinatorResult.RootElement.GetProperty("other").GetProperty("props").GetProperty("placeholder").GetString() == "What should this coordinator accomplish?" &&
        coordinatorResult.RootElement.GetProperty("code").GetProperty("children")[0].GetProperty("props").GetProperty("aria-label").GetString() == "Coordinator goal",
        "协调器编辑内容、事件或未确认的文本框被改动。");
}
static void CheckShortcutDisplay()
{
    const string code = """
    const UI={createElement:(tag,props,...children)=>({props,children})};
    const commands={open:{id:'open',label:'Open Conversation Picker'}},categories={navigation:'Navigation'};
    let saved='';function Shortcuts(){const groups=Object.keys(categories).map(category=>({title:categories[category],items:Object.values(commands)}));return groups.map(group=>UI.createElement('section',{title:group.title},group.items.map(entry=>UI.createElement('row',{commandId:entry.id,label:entry.label,bindings:[],onSaveBinding:()=>saved=entry.id,onResetToDefault:()=>{}}))));}
    function Search({query:a,onQueryChange:b,placeholder:c='Search shortcuts...'}){return UI.createElement('input',{value:a,onChange:b,placeholder:c});}
    function Other({placeholder:c='Search shortcuts...'}){return c;}
    const view=Shortcuts();view[0].children[0][0].props.onSaveBinding();
    console.log(JSON.stringify({view,commands,categories,saved,search:Search({query:'',onQueryChange:()=>{}}),custom:Search({placeholder:'Search shortcuts...'}),other:Other({})}));
    """;
    var labels = new Dictionary<string, string> { ["Open Conversation Picker"] = "打开对话选择器", ["Navigation"] = "导航", ["Search shortcuts..."] = "搜索快捷键…" };
    var texts = JavaScriptUi.Extract(code, "web/main.js").SelectMany(g => g.Texts).ToList();
    var map = texts.Where(t => labels.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => labels[t.Source]);
    using var document = JsonDocument.Parse(Node(JavaScriptUi.Apply(code, texts, map))); var result = document.RootElement;
    Assert(result.GetProperty("view")[0].GetProperty("props").GetProperty("title").GetString() == "导航" &&
        result.GetProperty("view")[0].GetProperty("children")[0][0].GetProperty("props").GetProperty("label").GetString() == "打开对话选择器" &&
        result.GetProperty("saved").GetString() == "open" && result.GetProperty("commands").GetProperty("open").GetProperty("label").GetString() == "Open Conversation Picker" &&
        result.GetProperty("categories").GetProperty("navigation").GetString() == "Navigation", "快捷键显示漏翻，或命令元数据、分类身份及回调参数被改动。");
    Assert(result.GetProperty("search").GetProperty("props").GetProperty("placeholder").GetString() == "搜索快捷键…" &&
        result.GetProperty("custom").GetProperty("props").GetProperty("placeholder").GetString() == "Search shortcuts..." && result.GetProperty("other").GetString() == "Search shortcuts...",
        "默认搜索提示漏翻，或自定义提示、非界面默认参数被改动。");
}
static void Check2321Regressions()
{
    const string webCode = """
    const UI={useMemo:f=>f(),createElement:(tag,props,...children)=>typeof tag==='function'?tag({...(props||{}),children}):({tag,props,children})};
    const schema={ContextScopeItemSchema:{}};
    class DP{constructor(scope,extra,description,title,icon,subtitle,trailing){this.scope=scope;this.description=description;this.title=title;this.trailing=trailing;}}
    const Vb=(s,v)=>v;
    function CmdItem(b,c){return new DP(Vb(schema.ContextScopeItemSchema,{scopeItem:{case:'slashCommand',value:{info:b.info}}}),[],b.description,b.title,null,c,c?{subtitle:c,description:b.description||b.info?.modelFacingText}:void 0);}
    const sysBoost=CmdItem({info:{name:'boost',type:1,modelFacingText:'model instructions'},title:'boost',description:'Invoke the Boost multi-agent orchestrator for complex tasks.'},'Plugin');
    const customCmd=CmdItem({info:{name:'my-cmd',type:2,modelFacingText:'fallback prompt'},title:'my-cmd',description:''},'Custom');

    const QuotaRow=({bucket:a,title:b,detail:c})=>{c=c&&a.subtext?`${c}, ${a.subtext[0].toLowerCase()}${a.subtext.slice(1)}`:c||a.subtext;return UI.createElement('div',null,UI.createElement('span',null,b),c&&UI.createElement('span',null,c));};
    const QuotaGroup=({group:a})=>UI.createElement('section',null,UI.createElement('h4',null,a.displayName),a.buckets.map((b,i)=>UI.createElement(QuotaRow,{key:i,bucket:b,title:b.label,detail:b.detail})));
    const RenderQuotas=groups=>groups.map(n=>UI.createElement('div',null,UI.createElement('h3',null,n.displayName),n.buckets.map(b=>QuotaRow({bucket:b,title:'Daily limit',detail:b.label}))));
    const quotaGroupView=QuotaGroup({group:{displayName:'Gemini 3 Pro (High)',buckets:[{label:'Weekly limit',detail:'Weekly limit',subtext:'Resets in 4d 3h'},{label:'5h limit',subtext:'Resets in <1m'}]}});
    const quotaDaily=QuotaRow({bucket:{},title:'Daily limit',detail:'Resets in 2h 15m'});
    const quotaListView=RenderQuotas([{displayName:'Gemini 3 Flash',buckets:[{label:'Weekly limit, resets in 4d 3h'}]}]);

    let suffixEffects=0;const nextCount=()=>++suffixEffects;
    const fileListView=UI.createElement('div',null,[2,' file',nextCount()===1?'':'s']).children[0];
    const changeSpanView=UI.createElement('span',null,2,' change',nextCount()===1?'':'s');
    const unmappedSpanView=UI.createElement('span',null,2,' unknownword',nextCount()===1?'':'s');
    const commitSpanView=UI.createElement('span',null,'Commit ',2,' file',' ',2===1?'change':'changes',' to');
    const budgetWarnOne=UI.createElement('div',null,`${1} ${1===1?'rule':'rules'} exceeded the rules budget and ${1===1?'was':'were'} demoted.`);
    const budgetWarnTwo=UI.createElement('div',null,`${2} ${2===1?'rule':'rules'} exceeded the rules budget and ${2===1?'was':'were'} demoted.`);

    const ENb=(a,b)=>`${a} ${b}${a===1?'':'s'}`;
    const pT=(a,b='item')=>`${a} ${b}${a===1?'':'s'}`;
    const nestedDelete=UI.createElement('p',null,`This deletes ${ENb(3,'call recording')} (${'12 KB'}).`);
    const nestedStop=UI.createElement('h3',null,`Stop ${pT(2)}?`);

    const optionData=[{label:'Fast',description:'Quick responses'},{label:'Deep',description:'Thorough analysis'}];
    const mappedOptions=optionData.map(({label,description})=>UI.createElement('div',null,label,description));

    const logicHelper=text=>({raw:text});
    const {toolbarView,hostView}=function ToolbarAndHosts(){
      const toolBtn=(text,onClick)=>UI.createElement('button',{tooltipText:text,onClick});
      const hostHdr=(title,items)=>UI.createElement('div',null,UI.createElement('span',null,title),items.length);
      return{toolbarView:toolBtn('Zoom out',()=>{}),hostView:hostHdr('Remote Hosts',[])};
    }();
    const untouchedHelper=logicHelper('Zoom out');

    const track=(e,p)=>p;
    function ModelSelector(K,d){
      const {selectedLabel}=UI.useMemo(()=>{
        let l=K.length===1?d:'No Model Selected';
        if(K.length>1)l=`${K.length} models selected`;
        return{selectedLabel:l};
      },[K,d]);
      const telemetry=track('select',{model:d||'No Model Selected'});
      return{view:UI.createElement('span',null,selectedLabel),telemetry};
    }
    const selectorEmpty=ModelSelector([],''),selectorMulti=ModelSelector(['a','b'],''),selectorSingle=ModelSelector(['a'],'Gemini 3 Pro');

    const Tooltip=({children,...props})=>({props,children});
    const preBlock=UI.createElement('pre',null,UI.createElement('code',null,'const NoModelSelected = "No Model Selected";'),UI.createElement(Tooltip,{id:'copy-tip',place:'top',content:'Copy code'}));
    console.log(JSON.stringify({sysBoost,customCmd,quotaGroupView,quotaDaily,quotaListView,suffixEffects,fileListView,changeSpanView,unmappedSpanView,commitSpanView,budgetWarnOne,budgetWarnTwo,nestedDelete,nestedStop,mappedOptions,toolbarView,hostView,untouchedHelper,selectorEmpty,selectorMulti,selectorSingle,preBlock}));
    """;

    var mapSources = new Dictionary<string, string>
    {
        ["Invoke the Boost multi-agent orchestrator for complex tasks."] = "调用 Boost 多智能体编排器处理复杂任务。",
        ["Weekly limit"] = "每周额度",
        ["Daily limit"] = "每日额度",
        ["⟪AGC0⟫ limit"] = "⟪AGC0⟫额度",
        ["Resets in <1m"] = "将在 <1 分钟后重置",
        ["Resets in ⟪AGC0⟫"] = "将在 ⟪AGC0⟫后重置",
        ["⟪AGC0⟫d ⟪AGC1⟫h"] = "⟪AGC0⟫ 天 ⟪AGC1⟫ 小时",
        ["⟪AGC0⟫h ⟪AGC1⟫m"] = "⟪AGC0⟫ 小时 ⟪AGC1⟫ 分钟",
        ["⟪AGC0⟫d"] = "⟪AGC0⟫ 天",
        ["⟪AGC0⟫h"] = "⟪AGC0⟫ 小时",
        ["⟪AGC0⟫m"] = "⟪AGC0⟫ 分钟",
        ["⟪AGC0⟫s"] = "⟪AGC0⟫ 秒",
        ["Weekly limit, resets in ⟪AGC0⟫"] = "每周额度，将在 ⟪AGC0⟫后重置",
        [" file"] = " 个文件",
        [" change"] = " 处变更",
        ["Commit "] = "提交 ",
        ["change"] = "的更改",
        ["changes"] = "的更改",
        [" to"] = "至",
        ["rule"] = "条规则",
        ["rules"] = "条规则",
        ["⟪AGC0⟫ ⟪AGC1⟫ exceeded the rules budget and ⟪AGC2⟫ demoted."] = "⟪AGC0⟫ ⟪AGC1⟫超出规则预算，⟪AGC2⟫已降级。",
        ["⟪AGC0⟫ call recording"] = "⟪AGC0⟫ 段通话录音",
        ["This deletes ⟪AGC0⟫ (⟪AGC1⟫)."] = "此操作将删除 ⟪AGC0⟫（⟪AGC1⟫）。",
        ["⟪AGC0⟫ item"] = "⟪AGC0⟫ 个项目",
        ["Stop ⟪AGC0⟫?"] = "要停止 ⟪AGC0⟫ 吗？",
        ["Fast"] = "快速",
        ["Quick responses"] = "快速响应",
        ["Deep"] = "深度",
        ["Thorough analysis"] = "深度分析",
        ["Zoom out"] = "缩小",
        ["Remote Hosts"] = "远程主机",
        ["No Model Selected"] = "未选择模型",
        ["⟪AGC0⟫ models selected"] = "已选择 ⟪AGC0⟫ 个模型",
        ["Copy code"] = "复制代码"
    };
    var webTexts = JavaScriptUi.Extract(webCode, "web/main.js").SelectMany(g => g.Texts).ToList();
    Assert(!webTexts.Any(t => t.Source == "const NoModelSelected = \"No Model Selected\";"), "<pre> 内代码文本不应进入提取。");
    var webMap = webTexts.Where(t => mapSources.ContainsKey(t.Source)).DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => mapSources[t.Source]);
    using var webResult = JsonDocument.Parse(Node(JavaScriptUi.Apply(webCode, webTexts, webMap)));
    var w = webResult.RootElement;

    Assert(w.GetProperty("sysBoost").GetProperty("description").GetString() == mapSources["Invoke the Boost multi-agent orchestrator for complex tasks."] &&
        w.GetProperty("sysBoost").GetProperty("trailing").GetProperty("description").GetString() == mapSources["Invoke the Boost multi-agent orchestrator for complex tasks."] &&
        w.GetProperty("customCmd").GetProperty("trailing").GetProperty("description").GetString() == "fallback prompt",
        "2.32.1 斜杠命令第 3 参数及末尾选项说明未汉化，或错误改动自定义命令回退文本。");
    Assert(w.GetProperty("quotaGroupView").GetProperty("children")[0].GetProperty("children")[0].GetString() == "Gemini 3 Pro (High)" &&
        w.GetProperty("quotaGroupView").GetProperty("children")[1][0].GetProperty("children")[0].GetProperty("children")[0].GetString() == "每周额度" &&
        w.GetProperty("quotaGroupView").GetProperty("children")[1][0].GetProperty("children")[1].GetProperty("children")[0].GetString() == "每周额度，将在 4 天 3 小时后重置" &&
        w.GetProperty("quotaGroupView").GetProperty("children")[1][1].GetProperty("children")[0].GetProperty("children")[0].GetString() == "5 小时额度" &&
        w.GetProperty("quotaGroupView").GetProperty("children")[1][1].GetProperty("children")[1].GetProperty("children")[0].GetString() == "将在 <1 分钟后重置" &&
        w.GetProperty("quotaDaily").GetProperty("children")[0].GetProperty("children")[0].GetString() == "每日额度" &&
        w.GetProperty("quotaDaily").GetProperty("children")[1].GetProperty("children")[0].GetString() == "将在 2 小时 15 分钟后重置" &&
        w.GetProperty("quotaListView")[0].GetProperty("children")[0].GetProperty("children")[0].GetString() == "Gemini 3 Flash" &&
        w.GetProperty("quotaListView")[0].GetProperty("children")[1][0].GetProperty("children")[1].GetProperty("children")[0].GetString() == "每周额度，将在 4 天 3 小时后重置",
        "2.32.1 局部配额标题、动态时长/周期倒计时或不含 sharedModels 的分组显示未正确汉化。");
    Assert(w.GetProperty("suffixEffects").GetInt32() == 3 &&
        string.Concat(w.GetProperty("fileListView").EnumerateArray().Skip(1).Select(x => x.GetString())) == " 个文件" &&
        string.Concat(w.GetProperty("changeSpanView").GetProperty("children").EnumerateArray().Skip(1).Select(x => x.GetString())) == " 处变更" &&
        string.Concat(w.GetProperty("unmappedSpanView").GetProperty("children").EnumerateArray().Skip(1).Select(x => x.GetString())) == " unknownwords" &&
        string.Concat(w.GetProperty("commitSpanView").GetProperty("children").EnumerateArray().Select(x => x.ToString())) == "提交 2 个文件 的更改至" &&
        w.GetProperty("budgetWarnOne").GetProperty("children")[0].GetString() == "1 条规则超出规则预算，已降级。" &&
        w.GetProperty("budgetWarnTwo").GetProperty("children")[0].GetString() == "2 条规则超出规则预算，已降级。",
        "JSX 兄弟复数后缀吞并、句内连接词/助动词消隐、求值次数或未译原文保留失败。");
    Assert(w.GetProperty("nestedDelete").GetProperty("children")[0].GetString() == "此操作将删除 3 段通话录音（12 KB）。" &&
        w.GetProperty("nestedStop").GetProperty("children")[0].GetString() == "要停止 2 个项目 吗？",
        "复数辅助函数与外层模板组合翻译失败。");
    Assert(w.GetProperty("mappedOptions")[0].GetProperty("children")[0].GetString() == "快速" &&
        w.GetProperty("mappedOptions")[1].GetProperty("children")[1].GetString() == "深度分析",
        ".map 对象解构参数展开汉化失败。");
    Assert(w.GetProperty("toolbarView").GetProperty("props").GetProperty("tooltipText").GetString() == "缩小" &&
        w.GetProperty("hostView").GetProperty("children")[0].GetProperty("children")[0].GetString() == "远程主机" &&
        w.GetProperty("untouchedHelper").GetProperty("raw").GetString() == "Zoom out",
        "局部纯显示辅助函数未汉化，或普通非显示辅助函数被误改。");
    Assert(w.GetProperty("selectorEmpty").GetProperty("view").GetProperty("children")[0].GetString() == "未选择模型" &&
        w.GetProperty("selectorEmpty").GetProperty("telemetry").GetProperty("model").GetString() == "No Model Selected" &&
        w.GetProperty("selectorMulti").GetProperty("view").GetProperty("children")[0].GetString() == "已选择 2 个模型" &&
        w.GetProperty("selectorSingle").GetProperty("view").GetProperty("children")[0].GetString() == "Gemini 3 Pro",
        "useMemo 解构返回值汉化失败，或遥测事件 / 单模型显示名被误改。");
    Assert(w.GetProperty("preBlock").GetProperty("children")[0].GetProperty("children")[0].GetString() == "const NoModelSelected = \"No Model Selected\";" &&
        w.GetProperty("preBlock").GetProperty("children")[1].GetProperty("props").GetProperty("content").GetString() == "复制代码",
        "<pre> 保护区内代码块被改动，或 Portal Tooltip 未被豁免提取。");

    // Desktop app.asar 新覆盖槽位：createTray / tray.js / showOpenDialog / showSheet / reportError / MenuUpdateStep
    const string trayAssignJs = """
    let calls=0;const nextCount=c=>()=>{calls++;return c;};const item={label:''};
    function run(c){const f=nextCount(c);const n=f();item.label=(n>0?`${n}`:'No')+' agent'+(n===1?'':'s')+' running';return item.label;}
    function runExpr(c){const f=nextCount(c);item.label=(f()>0?`${f()}`:'No')+' agent'+(f()===1?'':'s')+' running';return item.label;}
    console.log(JSON.stringify({z:run(0),m:run(2),e0:runExpr(0),e2:runExpr(2),calls}));
    """;
    var trayTexts = JavaScriptUi.Extract(trayAssignJs, "asar/dist/tray.js", desktop: true).SelectMany(g => g.Texts).ToList();
    var trayDict = trayTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key, t => t.Source == "No agents running" ? "暂无运行中的智能体" : "⟪AGC0⟫ 个智能体正在运行");
    using var trayDoc = JsonDocument.Parse(Node(JavaScriptUi.Apply(trayAssignJs, trayTexts, trayDict)));
    var tr = trayDoc.RootElement;
    Assert(tr.GetProperty("z").GetString() == "暂无运行中的智能体" && tr.GetProperty("m").GetString() == "2 个智能体正在运行" &&
        tr.GetProperty("e0").GetString() == "No agents running" && tr.GetProperty("e2").GetString() == "2 agents running" &&
        tr.GetProperty("calls").GetInt32() == 7,
        "tray.js 应只改写已确认的计数变量，保留其他表达式及其求值次数。");

    const string countEffectsCode = """
    const A={createElement:(tag,props,...children)=>({children})};
    let effects=0;const item={label:''};
    function plural(n,word='item'){return `${n} ${word}${(++effects,n===1)?'':'s'}`;}
    async function asyncPlural(n,word='item'){return `${n} ${word}${n===1?'':'s'}`;}
    function* generatorPlural(n,word='item'){return `${n} ${word}${n===1?'':'s'}`;}
    function label(n){item.label=(n>0?`${n+1}`:'No')+' agent'+(n===1?'':'s')+' running';return item.label;}
    const view=A.createElement('span',null,plural(2,'file'),asyncPlural(2,'file'),generatorPlural(2,'file'));
    console.log(JSON.stringify({view,label:label(2),effects}));
    """;
    var effectsTexts = JavaScriptUi.Extract(countEffectsCode, "asar/dist/tray.js", desktop: true).SelectMany(g => g.Texts).ToList();
    var effectsMap = effectsTexts.DistinctBy(t => t.Key).ToDictionary(t => t.Key,
        t => t.Source.Contains('⟪') ? "⟪AGC0⟫ 个文件" : "暂无运行中的智能体");
    Assert(Node(JavaScriptUi.Apply(countEffectsCode, effectsTexts, effectsMap)) == Node(countEffectsCode),
        "非标准计数、带副作用的复数条件及异步或生成器调用应保持原实现。");

    const string desktopCode = """
    const results=[];
    const createTray=items=>results.push({tray:items});
    const electron={dialog:{showOpenDialog:(w,o)=>{if(!o){o=w;}results.push({open:o});}}};
    const host={showSheet:(w,o)=>results.push({sheet:o}),reportError:(e,l,t,w)=>results.push({err:t})};
    createTray([{id:'running-agents',label:'No agents running',sublabel:'Idle'}]);
    electron.dialog.showOpenDialog({title:'Open workspace'});
    host.showSheet(null,{type:'info',title:'Stop SSH server',message:'Not connected',detail:'Reconnect first.'});
    host.reportError(null,'srv','Sign-in failed',null);
    console.log(JSON.stringify(results));
    """;
    var desktopMap = new Dictionary<string, string>
    {
        ["No agents running"] = "暂无运行中的智能体", ["Idle"] = "空闲",
        ["Open workspace"] = "打开工作区", ["Stop SSH server"] = "停止 SSH 服务器",
        ["Not connected"] = "未连接", ["Reconnect first."] = "请先重新连接。", ["Sign-in failed"] = "登录失败"
    };
    var dTexts = JavaScriptUi.Extract(desktopCode, "asar/dist/main.js", desktop: true).SelectMany(g => g.Texts).ToList();
    using var dDoc = JsonDocument.Parse(Node(JavaScriptUi.Apply(desktopCode, dTexts, dTexts.ToDictionary(t => t.Key, t => desktopMap[t.Source]))));
    var arr = dDoc.RootElement;
    Assert(arr[0].GetProperty("tray")[0].GetProperty("label").GetString() == "暂无运行中的智能体" &&
        arr[0].GetProperty("tray")[0].GetProperty("sublabel").GetString() == "空闲" &&
        arr[1].GetProperty("open").GetProperty("title").GetString() == "打开工作区" &&
        arr[2].GetProperty("sheet").GetProperty("title").GetString() == "停止 SSH 服务器" &&
        arr[2].GetProperty("sheet").GetProperty("detail").GetString() == "请先重新连接。" &&
        arr[3].GetProperty("err").GetString() == "登录失败",
        "桌面端 createTray / showOpenDialog / showSheet / reportError 提取汉化失败。");

    const string updaterCode = "var MenuUpdateStep;(function(MenuUpdateStep){MenuUpdateStep['CheckForUpdates']='Check for Updates...';})(MenuUpdateStep||(MenuUpdateStep={}));console.log(JSON.stringify({step:MenuUpdateStep.CheckForUpdates}));";
    var upTexts = JavaScriptUi.Extract(updaterCode, "asar/dist/updater.js", desktop: true).SelectMany(g => g.Texts).ToList();
    using var upDoc = JsonDocument.Parse(Node(JavaScriptUi.Apply(updaterCode, upTexts, upTexts.ToDictionary(t => t.Key, _ => "检查更新…"))));
    Assert(upDoc.RootElement.GetProperty("step").GetString() == "检查更新…", "updater.js MenuUpdateStep 映射未汉化。");

    Assert(AttProject.NormalizeImportedText(" file", " 个文件") == " 个文件", "应保留人工指定的前导连接空格。");
    Assert(AttProject.NormalizeImportedText("\nHello\n", " 你好 \n") == "\n 你好 \n", "应恢复原文换行并保留人为水平空格。");
    Assert(AttProject.NormalizeImportedText(" (Enter)", " （Enter） ") == "（Enter）", "紧贴全角中文括号的多余 ASCII 空格应自动消除。");
    Assert(AttProject.NormalizeImportedText(" failed.", "失败。 ") == "失败。", "紧贴全角句号的多余 ASCII 空格应自动消除。");
    Assert(ProtectedTerms.NeedsTranslation("A "), "单字母冠词前缀 'A ' 应判定为需要翻译。");
}
static void CheckNativeHook()
{
    using var fixture = new Fixture(); var prepared = fixture.Prepare(); PatchInstaller.Apply(prepared);
    var expanded = ExpandedWebBundle.DirectoryPath(fixture.App, prepared.Receipt.BundleHash!);
    var hook = Path.Combine(fixture.Root, "hook.cjs");
    using (var asar = new AsarArchive(fixture.App.Asar)) File.WriteAllBytes(hook, asar.Read(NativeBundleAdapter.HookFile));
    var root = JavaScriptUi.Quote(Path.Combine(fixture.Root, "resources")); var module = JavaScriptUi.Quote(hook);
    const string delegated = "const defaults=require('./lsDefaults');function start(options){const {wsl:guest}=options;const args=[...(0,defaults.baseLsArgs)({csrfToken:options.token}),'--enable_sidecars'];return args;}";
    var adapted = NativeBundleAdapter.Attach(delegated) ?? throw new Exception("未识别共享参数模块的启动入口。");
    Assert(NativeBundleAdapter.Attach(delegated.Replace("./lsDefaults", "./unknown", StringComparison.Ordinal)) is null,
        "未知模块的同名函数被误认为原生启动入口。");
    using var delegatedResult = JsonDocument.Parse(Node($$"""
    Object.defineProperty(process,'resourcesPath',{value:{{root}}});
    let calls=0;
    const start=new Function('require',{{JavaScriptUi.Quote(adapted.Code)}}+';return start;')(name=>
      name==='./lsDefaults'?{baseLsArgs:options=>{calls++;return ['--csrf_token',options.csrfToken];} }:require({{module}}));
    console.log(JSON.stringify({native:start({wsl:false,token:'original-token'}),wsl:start({wsl:true,token:'wsl-token'}),calls}));
    """));
    var delegatedRoot = delegatedResult.RootElement;
    Assert(delegatedRoot.GetProperty("native").EnumerateArray().Select(a => a.GetString()).SequenceEqual(
            new[] { "--csrf_token", "original-token", "--enable_sidecars", "--web_bundle_path", expanded }) &&
        delegatedRoot.GetProperty("wsl").EnumerateArray().Select(a => a.GetString()).SequenceEqual(
            new[] { "--csrf_token", "wsl-token", "--enable_sidecars" }) && delegatedRoot.GetProperty("calls").GetInt32() == 2,
        "共享参数入口未加载中文资源，或改变了参数求值、sidecar 和 WSL 行为。");
    var output = Node($$"""
    Object.defineProperty(process,'resourcesPath',{value:{{root}}});
    const m=require({{module}}),fs=require('fs'),path=require('path');
    const invoke=wsl=>{const args=[];m.addBundle(args,wsl);return args;};
    const valid=invoke(false),wsl=invoke(true);
    const icon=path.join(valid[1],'symbols-icons/icons/files/code.svg'),original=fs.readFileSync(icon);
    fs.writeFileSync(icon,'corrupt icon');const corrupt=invoke(false);
    fs.unlinkSync(icon);const missing=invoke(false);
    fs.writeFileSync(icon,original);
    const binary=path.join({{root}},'bin','language_server.exe'),stat=fs.statSync(binary),bytes=fs.readFileSync(binary);
    bytes[0]^=1;fs.writeFileSync(binary,bytes);fs.utimesSync(binary,stat.atime,stat.mtime);
    console.log(JSON.stringify([valid,wsl,corrupt,missing,invoke(false)]));
    """);
    using var parsed = JsonDocument.Parse(output);
    Assert(parsed.RootElement[0][0].GetString() == "--web_bundle_path" && parsed.RootElement[0][1].GetString() == expanded &&
        parsed.RootElement.EnumerateArray().Skip(1).All(a => a.GetArrayLength() == 0),
        "原生入口未使用完整资源目录，或资源损坏、缺失、服务变化及 WSL 的回退失效。");
}

sealed class Fixture : IDisposable
{
    public string Root { get; } = Path.Combine(Path.GetFullPath("work/checks"), Guid.NewGuid().ToString("N"));
    public string Data => Path.Combine(Root, "state");
    public Installation App { get; }
    public TranslationPackage Package { get; }
    public Fixture(string loader = "function start(options){const {wsl}=options;const args=['--standalone','--subclient_type','hub','--csrf_token'];return args;}",
        string resourcePath = "unchanged.bin")
    {
        Directory.CreateDirectory(Path.Combine(Root, "resources", "bin"));
        File.Copy(Environment.ProcessPath!, Path.Combine(Root, "Antigravity.exe"));
        var zipBytes = new MemoryStream();
        using (var zip = new ZipArchive(zipBytes, ZipArchiveMode.Create, true))
            foreach (var (name, text) in new Dictionary<string, string> { ["index.html"] = "<script src=\"/main.js\"></script>",
                         ["main.js"] = "A.createElement('button',null,'Copy');", [resourcePath] = "untouched resource",
                         ["symbols-icons/icons/files/code.svg"] = "<svg xmlns=\"http://www.w3.org/2000/svg\"><path d=\"M0 0h16v16\"/></svg>",
                         ["workers/example.mjs"] = "export const workerName='fixture';" })
            { using var writer = new StreamWriter(zip.CreateEntry(name).Open()); writer.Write(text); }
        using (var server = File.Create(Path.Combine(Root, "resources", "bin", "language_server.exe")))
        { server.Write("MZ fixture web_bundle_path"u8); server.Write(zipBytes.ToArray()); server.Write("suffix"u8); }
        WriteAsar(Path.Combine(Root, "resources", "app.asar"), new()
        {
            ["package.json"] = "{\"name\":\"antigravity\",\"version\":\"99.99.0\",\"main\":\"dist/main.js\"}",
            ["dist/menu.js"] = "const menu=[{label:'Copy',role:'copy',id:'Copy'}];",
            ["dist/languageServer.js"] = loader
        });
        App = AppLocator.Inspect(Root);
        var scan = SourceScanner.Scan(App);
        Package = new(scan.Groups.SelectMany(g => g.Texts).DistinctBy(t => t.Key).Select(t => new TranslationEntry(t.Key, t.Source, "复制")).ToList());
    }
    public PreparedPatch Prepare() => PatchBuilder.Prepare(App, Package, Path.Combine(Root, "prepare-" + Guid.NewGuid().ToString("N")), Data);
    public void Dispose() { if (Directory.Exists(Root)) Directory.Delete(Root, true); }
    private static void WriteAsar(string path, Dictionary<string, string> files)
    {
        var header = new JsonObject { ["files"] = new JsonObject() }; var offset = 0;
        foreach (var (name, text) in files)
        {
            var parts = name.Split('/'); var directory = header["files"]!.AsObject();
            foreach (var part in parts[..^1]) { directory[part] ??= new JsonObject { ["files"] = new JsonObject() }; directory = directory[part]!["files"]!.AsObject(); }
            var bytes = Encoding.UTF8.GetBytes(text); directory[parts[^1]] = new JsonObject { ["offset"] = offset.ToString(), ["size"] = bytes.Length }; offset += bytes.Length;
        }
        var json = JsonSerializer.SerializeToUtf8Bytes(header); var padded = (json.Length + 3) / 4 * 4;
        using var output = new BinaryWriter(File.Create(path)); output.Write(4u); output.Write((uint)(8 + padded)); output.Write((uint)(4 + padded)); output.Write((uint)json.Length);
        output.Write(json); output.Write(new byte[padded - json.Length]); foreach (var text in files.Values) output.Write(Encoding.UTF8.GetBytes(text));
    }
}
