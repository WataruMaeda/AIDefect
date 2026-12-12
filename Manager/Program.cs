using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace AIDefect.Manager;
public static class Program {
 [STAThread] public static void Main()=>new Application().Run(new ManagerWindow());
}
public sealed class ManagerWindow:Window {
 readonly DockPanel root=new(){Margin=new Thickness(20)};
 readonly string[] ids={"IRONCLAD","SILENT","REGENT","NECROBINDER","DEFECT","HINAMORI"};
 readonly string[] names={"アイアンクラッド","サイレント","リージェント","ネクロバインダー","ディフェクト","雛森桃"};
 bool busy;
 public ManagerWindow(){Title="AIDefect Manager";Width=1050;Height=800;MinWidth=650;MinHeight=550;Content=root;Home();Closing+=(_,e)=>{if(busy){e.Cancel=true;MessageBox.Show("処理終了後に閉じてください。");}};}
 static Button Btn(string text,Action action){var b=new Button{Content=text,Padding=new Thickness(16,8,16,8),Margin=new Thickness(0,4,8,4)};b.Click+=(_,_)=>action();return b;}
 static TextBlock Text(string s,double size=14)=>new(){Text=s,FontSize=size,TextWrapping=TextWrapping.Wrap,Margin=new Thickness(0,4,0,4)};
 StackPanel Page(string title,bool back=true){root.Children.Clear();var p=new StackPanel();DockPanel.SetDock(p,Dock.Top);root.Children.Add(p);if(back)p.Children.Add(Btn("メインメニュー",()=>{if(!busy)Home();}));p.Children.Add(Text(title,26));return p;}
 ComboBox Characters(){var c=new ComboBox{ItemsSource=names,SelectedIndex=0,Margin=new Thickness(0,4,0,8)};return c;}
 static ComboBox Choice(IEnumerable<string> items,int index=0)=>new(){ItemsSource=items,SelectedIndex=index,Margin=new Thickness(0,4,0,8)};
 static void Field(StackPanel p,string name,Control c){p.Children.Add(Text(name));p.Children.Add(c);}
 void Home(){var p=Page("AIDefect Manager",false);p.Children.Add(Btn("計測 — 自動ラン",Measure));p.Children.Add(Btn("結果確認 — 全体・個別",()=>Results()));p.Children.Add(Btn("AI学習・モデル管理",Training));p.Children.Add(Btn("リプレイ — 異常再現・行動確認",Replay));p.Children.Add(Btn("カード評価・Tier表",()=>Results(true)));}
 ProcessStartInfo Command(params string[] args){var psi=new ProcessStartInfo("wsl.exe"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};foreach(var a in new[]{"-d","Ubuntu-24.04","--cd","~","--exec","python3.12","AIDefect/manager.py"}.Concat(args))psi.ArgumentList.Add(a);return psi;}
 
 ProcessStartInfo TrainingCommand(params string[] args){
 var psi=Command();psi.ArgumentList[6]="AIDefect/training_manager.py";foreach(var a in args)psi.ArgumentList.Add(a);return psi;
 }
 string ActionLabel(string id){
 var parts=id.Split(':',2);var kind=parts[0];var obj=parts.Length>1?parts[1]:"";
 var action=kind switch{"END_TURN"=>"ターン終了","LEAVE"=>"画面退出","TAKE_REWARD"=>"報酬取得","MAP_MOVE"=>"マップ移動","REST_OPTION"=>"休憩所","SELECT_CARD"=>"カード選択","EVENT_OPTION"=>"イベント選択","BUY"=>"購入","CARD_REWARD_ALT"=>"カード報酬の別選択","PICK_CARD_REWARD"=>"カード報酬取得","USE_POTION"=>"ポーション使用","DISCARD_POTION"=>"ポーション破棄","CONFIRM_SELECTION"=>"選択確定","PICK_RELIC"=>"レリック選択","SKIP_RELIC"=>"レリック見送り","PICK_BUNDLE"=>"カードセット選択","MINIGAME_CELL"=>"ミニゲーム選択",_=>"その他の行動"};
 if(obj.StartsWith("CARD."))return action+"："+Localized("cards",obj.Substring(5),"title");
 if(obj.StartsWith("RELIC."))return action+"："+Localized("relic",obj.Substring(6),"title");
 if(obj.StartsWith("POTION."))return action+"："+Localized("potions",obj.Substring(7),"title");
 var target=obj switch{"<pad>"=>"", "<unk>"=>"詳細不明","REWARD:CardReward"=>"カード報酬","REWARD:GoldReward"=>"ゴールド","MAPNODE:Monster"=>"通常戦闘","MAPNODE:Unknown"=>"不明の部屋","MAPNODE:RestSite"=>"休憩所","MAPNODE:Shop"=>"ショップ","MAPNODE:Elite"=>"エリート","MAPNODE:Treasure"=>"宝箱","MAPNODE:Boss"=>"ボス","MAPNODE:Ancient"=>"古代人","REST:HEAL"=>"休息","REST:SMITH"=>"強化","SHOP:CARD_REMOVAL"=>"カード削除","ALT:SKIP"=>"見送り",_=>"詳細未翻訳"};
 return action+(target.Length>0?"："+target:"");
 }
 void Replay(){
 var p=Page("リプレイ");
 var tabs=new TabControl();root.Children.Add(tabs);
 var setup=new StackPanel{Margin=new Thickness(12)};
 var result=new DockPanel{Margin=new Thickness(12)};
 tabs.Items.Add(Tab("再現対象・実行",new ScrollViewer{Content=setup,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
 tabs.Items.Add(Tab("再現結果・行動確認",result));
 var errors=Choice(Array.Empty<string>());JsonElement[] rows=Array.Empty<JsonElement>();
 var game=new TextBox{Text="/mnt/d/SteamLibrary/steamapps/common/Slay the Spire 2"};
 Field(setup,"学習エラー（行動履歴あり）",errors);Field(setup,"ゲームのWSLパス",game);
 var status=Text("履歴を読み込んでください");setup.Children.Add(status);
 var saved=Choice(Array.Empty<string>());var step=new TextBox{Text="1",Width=100};var bar=new StackPanel();
 DockPanel.SetDock(bar,Dock.Top);result.Children.Add(bar);Field(bar,"保存済みリプレイ",saved);
 var details=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 var actions=new WrapPanel();bar.Children.Add(actions);result.Children.Add(details);
 ProcessStartInfo ReplayCommand(params string[] args){var psi=Command();psi.ArgumentList[6]="AIDefect/replay_manager.py";foreach(var a in args)psi.ArgumentList.Add(a);return psi;}
 async Task<JsonElement> Read(params string[] args){
 using var proc=Process.Start(ReplayCommand(args))!;var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 var raw=await output;if(proc.ExitCode!=0)throw new Exception("リプレイ情報を取得できませんでした。");
 using var doc=JsonDocument.Parse(raw);return doc.RootElement.Clone();}
 async Task RefreshSaved(){var data=await Read("saved");saved.ItemsSource=Arr(data).Select(x=>x.GetString()??"").ToArray();saved.SelectedIndex=0;}
 string NameOf(string id){if(id.StartsWith("CARD."))return Localized("cards",id.Substring(5),"title");if(id.StartsWith("MONSTER."))return Localized("monsters",id.Substring(8),"title");if(id.StartsWith("POTION."))return Localized("potions",id.Substring(7),"title");return id;}
 string State(JsonElement state){
 var lines=new List<string>{$"階層：{Str(state,"floor")} / HP：{Str(state,"hp")} / {Str(state,"max_hp")}"};
 if(state.TryGetProperty("tokens",out var ts))foreach(var t in Arr(ts)){
 var kind=Str(t,"kind");var zone=Str(t,"zone");var id=Str(t,"id");
 if(kind=="CREATURE"&&zone=="ENEMY"&&t.TryGetProperty("features",out var f)&&f.GetArrayLength()>=2)lines.Add($"敵：{NameOf(id)} HP {f[0]} / {f[1]}");
 if(kind=="CARD"&&zone=="HAND")lines.Add("手札："+NameOf(id));
 if(id=="POWER:HINAMORI_EMBER_STATE"||id=="POWER.HINAMORIMOD-CHANT_POWER")lines.Add((id.Contains("EMBER")?"火種：":"詠唱：")+t.GetProperty("features")[0].ToString());
 }
 return string.Join("\n",lines);}
 void ShowSummary(JsonElement x){
 var lines=new List<string>{$"結果：{Str(x,"status")}",$"シード：{Str(x,"seed")}",$"再生行動：{Str(x,"completed")} / {Str(x,"expected_steps")}"};
 if(x.TryGetProperty("final",out var f))lines.Add(State(f));
 if(x.TryGetProperty("frequent_actions",out var fa)){lines.Add("\n頻出行動");foreach(var a in Arr(fa))lines.Add($"{Str(a,"floor")}階：{(Str(a,"action")=="PLAY_CARD"?"カード使用："+NameOf(Str(a,"target")):ActionLabel(Str(a,"action")+":"+Str(a,"target")))} × {Str(a,"count")}");}
 details.Text=string.Join("\n",lines);}
 var refresh=Btn("学習エラー一覧更新",async ()=>{if(busy)return;busy=true;try{rows=Arr(await Read("list")).ToArray();errors.ItemsSource=rows.Select(x=>$"{Str(x,"date")} / {Str(x,"model")} / Ver.{Str(x,"version")} / {Str(x,"floor")}階 / {Str(x,"seed")} / {Str(x,"message")}").ToArray();errors.SelectedIndex=0;status.Text=$"再現可能な履歴：{rows.Length}件";}catch(Exception ex){status.Text=ex.Message;}finally{busy=false;}});
 setup.Children.Add(refresh);
 setup.Children.Add(Btn("リプレイ実行",async ()=>{
 if(busy||errors.SelectedIndex<0)return;var row=rows[errors.SelectedIndex];busy=true;setup.IsEnabled=false;status.Text="再現準備中";
 try{using var proc=Process.Start(ReplayCommand("run",Str(row,"model"),Str(row,"date"),Str(row,"seed"),game.Text))!;var err=proc.StandardError.ReadToEndAsync();string? line;
 while((line=await proc.StandardOutput.ReadLineAsync())!=null){using var doc=JsonDocument.Parse(line);var x=doc.RootElement;
 if(x.TryGetProperty("progress",out var progress))status.Text=progress.GetString();
 if(x.TryGetProperty("summary",out var summary)){if(summary.ValueKind==JsonValueKind.Object){ShowSummary(summary);tabs.SelectedIndex=1;}status.Text=Str(x,"exit_code")=="0"?"再現処理終了":"再現失敗。ログ："+Str(x,"log");}
 if(x.TryGetProperty("error",out var error))status.Text=error.GetString();}
 await proc.WaitForExitAsync();await err;await RefreshSaved();
 }catch(Exception){status.Text="リプレイ実行に失敗しました。";}finally{busy=false;setup.IsEnabled=true;}
 }));
 actions.Children.Add(Btn("保存一覧更新",async ()=>{if(busy)return;busy=true;try{await RefreshSaved();}catch(Exception ex){details.Text=ex.Message;}finally{busy=false;}}));
 actions.Children.Add(Btn("概要表示",async ()=>{if(busy||saved.SelectedIndex<0)return;busy=true;try{ShowSummary(await Read("summary",saved.Text));}catch(Exception ex){details.Text=ex.Message;}finally{busy=false;}}));
 actions.Children.Add(Text("行動番号"));actions.Children.Add(step);
 async Task ShowStep(int delta){if(busy||saved.SelectedIndex<0||!int.TryParse(step.Text,out var n)||n+delta<1)return;busy=true;try{n+=delta;var x=await Read("step",saved.Text,n.ToString());var a=x.GetProperty("selected");details.Text=$"行動 {n}："+(Str(a,"action")=="PLAY_CARD"?"カード使用："+NameOf(Str(a,"a")):ActionLabel(Str(a,"action")+":"+Str(a,"key")))+"\n対象："+NameOf(Str(a,"b"))+"\n"+State(x.GetProperty("before"));step.Text=n.ToString();}catch(Exception ex){details.Text=ex.Message;}finally{busy=false;}}
 actions.Children.Add(Btn("前へ",async ()=>await ShowStep(-1)));actions.Children.Add(Btn("表示",async ()=>await ShowStep(0)));actions.Children.Add(Btn("次へ",async ()=>await ShowStep(1)));
 refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 void Training(){
 var p=Page("AI学習・モデル管理");
 var pages=new TabControl();var basic=new StackPanel{Margin=new Thickness(12)};var settings=new StackPanel{Margin=new Thickness(12)};var execution=new DockPanel{Margin=new Thickness(12)};var info=new StackPanel();
 pages.Items.Add(Tab("基本設定",new ScrollViewer{Content=basic,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));pages.Items.Add(Tab("モデル設定",new ScrollViewer{Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));pages.Items.Add(Tab("学習状況",execution));
 var ch=Characters();ch.SelectedIndex=Array.IndexOf(ids,"HINAMORI");Field(basic,"キャラクター",ch);var support=Text("現在の学習対応：雛森桃");basic.Children.Add(support);
 var name=new TextBox{Text="hinamori-training"};var steps=new TextBox{Text="10000"};var device=Choice(new[]{"cpu","cuda"});var envs=Choice(Enumerable.Range(1,16).Select(i=>i.ToString()),1);
 var asc=Choice(Enumerable.Range(0,11).Select(i=>"A"+i));
 var game=new TextBox{Text="/mnt/d/SteamLibrary/steamapps/common/Slay the Spire 2"};
 var trainMode=Choice(new[]{"既存モデルを再開","新規モデルを作成"});Field(settings,"学習方式",trainMode);Field(settings,"保存先モデル名",name);name.IsReadOnly=true;Field(basic,"追加学習ステップ",steps);Field(basic,"学習アセンション",asc);Field(basic,"デバイス",device);Field(basic,"並列環境数",envs);Field(basic,"ゲームのWSLパス",game);
 var family=Choice(new[]{"アイアンクラッド（既定）"});var initial=Choice(new[]{"既定"});var initialPaths=new List<string>{""};var groups=new List<JsonElement[]>();
 Field(settings,"再開するモデル／新規学習の初期モデル",family);Field(settings,"バージョン",initial);
 string FamilyName(JsonElement e){var parts=Str(e,"path").Split('/');return parts.Length>=3&&parts[^2]=="checkpoints"?parts[^3]:parts.Length>=2?parts[^2]:Str(e,"name");}
 long Number(JsonElement e,string key)=>long.TryParse(Str(e,key),out var v)?v:-1;
 long FamilyVersion(string n){var m=System.Text.RegularExpressions.Regex.Match(n,@"(?:^|[-_])v(\d+)(?:[-_]+A\d+)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);return m.Success&&long.TryParse(m.Groups[1].Value,out var v)?v:0;}
 void SelectVersions(){var i=family.SelectedIndex;if(i<0||i>=groups.Count){initialPaths=new List<string>{""};initial.ItemsSource=new[]{"既定"};}else{var rows=groups[i];initialPaths=rows.Select(e=>Str(e,"path")).ToList();initial.ItemsSource=rows.Select(e=>$"Ver.{Str(e,"version")} / {Str(e,"total_steps")} ステップ"+(Str(e,"path").EndsWith("/latest.pt")?"（最新）":"（保存世代）")).ToArray();}initial.SelectedIndex=0;}
 bool Resume()=>trainMode.SelectedIndex==0;
 string SelectedFamily()=>family.SelectedIndex>=0&&family.SelectedIndex<groups.Count?FamilyName(groups[family.SelectedIndex][0]):"";
 void UpdateTrainingMode(){
 var selected=SelectedFamily();name.IsReadOnly=Resume();initial.IsEnabled=!Resume();
 if(Resume()){name.Text=selected;return;}
 var stem=string.IsNullOrEmpty(selected)?"hinamori-training":selected;
 var candidate=stem+"-new";int suffix=2;
 while(groups.Any(g=>string.Equals(FamilyName(g[0]),candidate,StringComparison.OrdinalIgnoreCase)))candidate=stem+"-new"+suffix++;
 name.Text=candidate;
 }
 family.SelectionChanged+=(_,_)=>{SelectVersions();UpdateTrainingMode();};
 trainMode.SelectionChanged+=(_,_)=>UpdateTrainingMode();
 var initialRefresh=Btn("初期モデル一覧更新",async ()=>{
 if(busy)return;busy=true;try{using var proc=Process.Start(TrainingCommand("models"))!;var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();if(proc.ExitCode!=0)throw new Exception(await err);using var doc=JsonDocument.Parse(await output);var ordered=Arr(doc.RootElement.Clone()).GroupBy(FamilyName).OrderByDescending(g=>FamilyVersion(g.Key)).ThenByDescending(g=>g.Key,StringComparer.OrdinalIgnoreCase).ToArray();groups=ordered.Select(g=>g.OrderByDescending(e=>Number(e,"version")).ThenByDescending(e=>Str(e,"path").EndsWith("/latest.pt")).ToArray()).ToList();family.ItemsSource=ordered.Select(g=>g.Key).Concat(new[]{"アイアンクラッド（既定）"}).ToArray();family.SelectedIndex=0;SelectVersions();if(groups.Count==0)trainMode.SelectedIndex=1;UpdateTrainingMode();}catch(Exception){MessageBox.Show("初期モデル一覧を取得できませんでした");}finally{busy=false;}
 });settings.Children.Add(initialRefresh);settings.Children.Add(Btn("モデル統合",()=>{
 if(busy)return;
 var names=groups.Select(g=>FamilyName(g[0])).ToArray();
 if(names.Length<2){MessageBox.Show("統合には2つ以上のモデルが必要です");return;}
 var panel=new StackPanel{Margin=new Thickness(16)};
 var source=Choice(names);var target=Choice(names,1);var adopt=Choice(new[]{"統合元の最新モデルを採用","統合先の最新モデルを採用"});
 Field(panel,"統合元（一覧から除外）",source);Field(panel,"統合先（残す名前）",target);Field(panel,"学習再開に使用する重み",adopt);
 panel.Children.Add(Text("重みの平均化は行いません。両方の保存世代と履歴を保持し、元データをバックアップします。"));
 var w=new Window{Title="モデル統合",Width=650,Height=420,Owner=this,Content=panel};
 var merge=Btn("統合を実行",async ()=>{
 if(busy||source.SelectedIndex<0||target.SelectedIndex<0||source.Text==target.Text){MessageBox.Show("異なるモデルを選択してください");return;}
 if(MessageBox.Show(source.Text+" → "+target.Text+"\n"+adopt.Text+"\n統合しますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 busy=true;panel.IsEnabled=false;
 try{
 using var proc=Process.Start(TrainingCommand("merge",source.Text,target.Text,adopt.SelectedIndex==0?"source":"target"))!;
 var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 using var doc=JsonDocument.Parse(await output);
 if(proc.ExitCode!=0){MessageBox.Show("統合失敗："+Str(doc.RootElement,"error"));return;}
 MessageBox.Show("統合完了\nバックアップ："+Str(doc.RootElement,"backup"));w.Close();
 }catch(Exception){MessageBox.Show("統合処理に失敗しました。バックアップとログを確認してください。");}
 finally{busy=false;panel.IsEnabled=true;}
 });
 panel.Children.Add(merge);w.ShowDialog();initialRefresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }));
 p.Dispatcher.BeginInvoke(new Action(()=>initialRefresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent))),System.Windows.Threading.DispatcherPriority.Loaded);
var experiment=new StackPanel{Margin=new Thickness(12)};
 var enablePriority=new CheckBox{Content="指定カード優先取得を有効にする"};
 experiment.Children.Add(enablePriority);
 var cap=Choice(new[]{"制限なし","1枚まで","2枚まで","3枚まで"});Field(experiment,"1種類あたりの報酬取得上限",cap);
 var until=Choice(new[]{"第1章のみ","第2章まで","全章"},2);Field(experiment,"優先取得する章",until);
 var checks=Locale("cards").Where(x=>x.Key.StartsWith("HINAMORIMOD-")&&x.Key.EndsWith(".title")).ToDictionary(x=>x.Key[..^6],x=>new CheckBox{Content=x.Value,ToolTip=Localized("cards",x.Key[..^6],"description"),Margin=new Thickness(0,3,0,3)});
 void SelectSet(params string[] keys){foreach(var pair in checks)if(keys.Contains(pair.Key.Replace("HINAMORIMOD-","").Replace("_MOMO","")))pair.Value.IsChecked=true;}
 var chant=new[]{"KIDO_PRODIGY","DEVOTED_HEART","CRAWLING_ROPE","DESIRE_TO_HELP","LIE"};
 experiment.Children.Add(Btn("詠唱獲得軸",()=>SelectSet(chant)));
 experiment.Children.Add(Btn("鬼道軸",()=>{SelectSet(chant.Concat(new[]{"KIDO_APPLICATION","FULL_INCANTATION","RESOLUTE_ACTION","ALLIED_RESCUE","KIDO_PRACTICE"}).ToArray());foreach(var c in checks.Values)if(c.Content?.ToString()?.StartsWith("破道の")==true||c.Content?.ToString()?.StartsWith("縛道の")==true)c.IsChecked=true;}));
 experiment.Children.Add(Btn("火傷軸",()=>SelectSet("AS_A_LIEUTENANT","FLAME_EXPLOSION","TOBIUME_SUPPORT","TOBIUME_BLAZING_FLAME","TOBIUME_FOLLOW_UP_STRIKE","ABOLISHING_FLAMES","CRAWLING_FLAME","UNHEALED_WOUNDS")));
 experiment.Children.Add(Btn("火種軸",()=>SelectSet("ORCHESTRATED_TRAGEDY","FLAME_RESTRAINT","ENTANGLED_FEELINGS","BLADE_OF_FURY","FALSE_TRUTH")));
 experiment.Children.Add(Btn("全解除",()=>{foreach(var c in checks.Values)c.IsChecked=false;}));
 foreach(var c in checks.Values)experiment.Children.Add(c);
 var rate=Choice(new[]{"10%","25%","50%","75%","90%"},2);Field(experiment,"探索率（対象提示時）",rate);experiment.Children.Add(Text("通常のAI判断と指定カード探索を混合します。"));
 pages.Items.Add(Tab("優先取得設定",new ScrollViewer{Content=experiment,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
 var status=Text("待機中");var progress=new ProgressBar{Height=20,Maximum=100};info.Children.Add(status);info.Children.Add(progress);
 var metrics=Text("累計 — / 勝率 — / 平均到達階 —");var clock=Text("経過 00:00:00 / 残り —");info.Children.Add(metrics);info.Children.Add(clock);
 var log=new TextBox{IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};
 var buttons=new WrapPanel();
 Button? start=null,stop=null,models=null;string active="";
 start=Btn("学習開始・再開",async ()=>{
 if(busy)return;if(ch.SelectedIndex<0||ids[ch.SelectedIndex]!="HINAMORI"){MessageBox.Show("このキャラクターの学習処理は未対応です");return;}if(!long.TryParse(steps.Text,out var n)||n<1){MessageBox.Show("正のステップ数を指定してください");return;}
 if(Resume()&&string.IsNullOrEmpty(SelectedFamily())){MessageBox.Show("再開する保存済みモデルを選択してください");return;}
 if(Resume())name.Text=SelectedFamily();
 if(!Resume()&&(name.Text.Contains("--")||groups.Any(g=>string.Equals(FamilyName(g[0]),name.Text,StringComparison.OrdinalIgnoreCase)))){MessageBox.Show("新規モデルには未使用の名前を指定してください。連続ハイフンは使用できません。");return;}
 if(!System.Text.RegularExpressions.Regex.IsMatch(name.Text,@"^[A-Za-z0-9_-]{1,64}$")){MessageBox.Show("モデル名は英数字・ハイフン・アンダースコアのみ");return;}
 if(initial.SelectedIndex<0||initial.SelectedIndex>=initialPaths.Count){MessageBox.Show("初期モデルを選択してください");return;}
 var priorityCards=checks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();
 if(enablePriority.IsChecked==true&&priorityCards.Length==0){MessageBox.Show("探索対象カードを選択してください");return;}
 var priorityJson=enablePriority.IsChecked==true?JsonSerializer.Serialize(new{cards=priorityCards,limit=cap.SelectedIndex,chapter=until.SelectedIndex+1,rate=new[]{0.1,0.25,0.5,0.75,0.9}[rate.SelectedIndex]}):"{}";
 if(enablePriority.IsChecked==true&&Resume()&&MessageBox.Show("既存モデルの重みを更新します。探索用の新規モデルを推奨します。続けますか？","確認",MessageBoxButton.YesNo)!=MessageBoxResult.Yes)return;
 experiment.IsEnabled=false;
 string initialPath=Resume()?"":initialPaths[initial.SelectedIndex];trainMode.IsEnabled=false;ch.IsEnabled=family.IsEnabled=initial.IsEnabled=initialRefresh.IsEnabled=false;pages.SelectedIndex=2;
 active=name.Text;busy=true;start!.IsEnabled=false;stop!.IsEnabled=true;models!.IsEnabled=false;name.IsEnabled=false;log.Clear();progress.Value=0;status.Text="起動中";
 long? baseline=null;long done=0;double speed=0;string result="";var watch=Stopwatch.StartNew();var began=DateTime.Now;
 string Duration(TimeSpan d)=>$"{(long)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}";
 clock.Text=$"開始 {began:yyyy/MM/dd HH:mm:ss} / 経過 00:00:00";
 steps.IsEnabled=device.IsEnabled=envs.IsEnabled=game.IsEnabled=asc.IsEnabled=false;metrics.Text="学習準備中";
 var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};timer.Tick+=(_,_)=>{
 var remaining=speed>0?TimeSpan.FromSeconds(Math.Min(31536000,Math.Max(0,n-done)/speed)):(TimeSpan?)null;
 clock.Text=$"開始 {began:yyyy/MM/dd HH:mm:ss} / 経過 {Duration(watch.Elapsed)} / 残り "+(remaining.HasValue?Duration(remaining.Value):"計測中")+(remaining.HasValue?$" / 終了予定 {DateTime.Now.Add(remaining.Value):yyyy/MM/dd HH:mm:ss}":"");
 };timer.Start();
 try{using var proc=new Process{StartInfo=TrainingCommand("train",active,n.ToString(),device.Text,envs.Text,game.Text,"--initial",initialPath,"--ascension",asc.SelectedIndex.ToString(),"--priority",priorityJson)};
 void Append(string? line){if(line==null)return;Dispatcher.BeginInvoke(new Action(()=>{
 try{using var doc=JsonDocument.Parse(line);var e=doc.RootElement;var state=Str(e,"state");if(state=="target"){baseline=Get(e,"baseline").GetInt64();status.Text="学習データ収集・PPO更新中";}else if(state=="log"){var msg=Str(e,"message");if(msg.Contains("ビルド準備中"))status.Text="ゲームエンジンのビルド中";else if(msg.Contains("MOD読み込み中"))status.Text="MOD読み込み中";else if(msg.Contains("雛森 PPO"))status.Text="モデル読み込み・学習準備中";log.AppendText(msg+Environment.NewLine);log.ScrollToEnd();}else if(state=="metrics"){var w=Str(e,"run_win_rate");metrics.Text=$"直近バッチ勝率 {(double.TryParse(w,System.Globalization.NumberStyles.Float,System.Globalization.CultureInfo.InvariantCulture,out var rate)?rate.ToString("P1"):"—")} / 平均到達階 {Str(e,"run_floor_mean")} / ラン数 {Str(e,"run_episodes")}";}else if(state=="progress"){
 var total=Get(e,"total_steps").GetInt64();if(Get(e,"baseline").ValueKind==JsonValueKind.Number)baseline=Get(e,"baseline").GetInt64();
 done=Math.Max(0,total-(baseline??total));progress.Value=Math.Min(100,100.0*done/n);speed=Get(e,"sps").GetDouble();
 status.Text=$"第{Str(e,"version")}世代 / 累計 {total:N0} / 追加 {done:N0} / {n:N0} / {speed:F0} ステップ/秒";
 }else if(Str(e,"state")=="finished"){result=Str(e,"reason");log.AppendText("保存先: "+Str(e,"checkpoint")+Environment.NewLine+"今回の異常回数: "+Str(e,"errors")+Environment.NewLine);}
 }catch(JsonException){}catch(InvalidOperationException){}
 }));}
 proc.OutputDataReceived+=(_,e)=>Append(e.Data);proc.ErrorDataReceived+=(_,e)=>Append(e.Data);proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();await proc.WaitForExitAsync();
 if(proc.ExitCode==0){progress.Value=100;status.Text="学習完了 — "+status.Text;}else status.Text=string.IsNullOrWhiteSpace(result)?"中断または異常終了 — 詳細ログを確認":result;
 }catch(Exception ex){status.Text="処理に失敗しました。設定と調査用ログを確認してください。";}finally{experiment.IsEnabled=true;timer.Stop();clock.Text=$"開始 {began:yyyy/MM/dd HH:mm:ss} / 終了 {DateTime.Now:yyyy/MM/dd HH:mm:ss} / 実行時間 {Duration(watch.Elapsed)} / 平均速度 {done/Math.Max(1,watch.Elapsed.TotalSeconds):F1} ステップ/秒";steps.IsEnabled=device.IsEnabled=envs.IsEnabled=game.IsEnabled=asc.IsEnabled=true;busy=false;start.IsEnabled=true;stop.IsEnabled=false;models.IsEnabled=true;name.IsEnabled=true;trainMode.IsEnabled=true;ch.IsEnabled=family.IsEnabled=initialRefresh.IsEnabled=true;initial.IsEnabled=!Resume();}
 });
 stop=Btn("中断・保存",async ()=>{try{using var proc=Process.Start(TrainingCommand("stop",active))!;await proc.WaitForExitAsync();status.Text="中断要求送信";}catch(Exception ex){status.Text=ex.Message;}});stop.IsEnabled=false;
 models=Btn("保存済みモデル一覧",async ()=>{if(busy)return;try{using var proc=Process.Start(TrainingCommand("models"))!;var output=proc.StandardOutput.ReadToEndAsync();var error=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();if(proc.ExitCode!=0)throw new Exception(await error);using var doc=JsonDocument.Parse(await output);var rows=Arr(doc.RootElement).Select(e=>new{モデル=Str(e,"name"),Version=Str(e,"version"),ステップ=Str(e,"total_steps"),パス=Str(e,"path")}).ToArray();var w=new Window{Title="保存済みモデル",Width=850,Height=400,Owner=this,Content=MakeGrid(rows)};w.ShowDialog();}catch(Exception ex){status.Text=ex.Message;}});
 var errors=Btn("学習エラー一覧",async ()=>{
 try{
 using var proc=Process.Start(TrainingCommand("errors",name.Text))!;
 var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 if(proc.ExitCode!=0){MessageBox.Show("エラー履歴を取得できませんでした");return;}
 using var doc=JsonDocument.Parse(await output);
 var entries=Arr(doc.RootElement).Select(e=>e.Clone()).ToArray();
 var rows=entries.Select(e=>new{発生日時=Str(e,"date"),世代=Str(e,"version"),階層=Str(e,"floor"),シード=Str(e,"seed"),内容=Str(e,"message"),累計ステップ=Str(e,"steps")}).ToArray();
 var grid=MakeGrid(rows);var detail=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Height=160};
 grid.SelectionChanged+=(_,_)=>{int i=Array.IndexOf((Array)rows,grid.SelectedItem);if(i>=0)detail.Text=Str(entries[i],"message")+Environment.NewLine+"調査用原文:"+Environment.NewLine+Str(entries[i],"original");};
 var panel=new DockPanel();var top=Text($"保存済みエラー {rows.Length} 件");DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
 var copy=Btn("全エラーの調査情報をコピー",()=>{Clipboard.SetText(JsonSerializer.Serialize(entries,new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping}));});
 DockPanel.SetDock(copy,Dock.Bottom);panel.Children.Add(copy);DockPanel.SetDock(detail,Dock.Bottom);panel.Children.Add(detail);panel.Children.Add(grid);
 new Window{Title="学習エラー一覧",Width=1050,Height=600,Owner=this,Content=panel}.ShowDialog();
 }catch(Exception){MessageBox.Show("エラー履歴の表示に失敗しました");}
 });
 buttons.Children.Add(start);buttons.Children.Add(stop);buttons.Children.Add(models);buttons.Children.Add(errors);
 buttons.Children.Add(Btn("学習警告一覧",async ()=>{
 try{
 using var proc=Process.Start(TrainingCommand("warnings",name.Text))!;
 var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 if(proc.ExitCode!=0){MessageBox.Show("警告履歴を取得できませんでした");return;}
 using var doc=JsonDocument.Parse(await output);var entries=Arr(doc.RootElement).Select(e=>e.Clone()).ToArray();
 var rows=entries.Select(e=>new{発生日時=Str(e,"date"),世代=Str(e,"version"),階層=Str(e,"floor"),内容=Str(e,"message"),対象=Localized("cards",Str(e,"target"),"title"),期待値=Str(e,"expected"),実際値=Str(e,"actual"),シード=Str(e,"seed")}).ToArray();
 var panel=new DockPanel();var top=Text($"保存済み警告 {rows.Length} 件（仕様不一致の疑い）");DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
 var detail=new TextBox{IsReadOnly=true,AcceptsReturn=true,TextWrapping=TextWrapping.Wrap,Height=140,VerticalScrollBarVisibility=ScrollBarVisibility.Auto};
 var grid=MakeGrid(rows);grid.SelectionChanged+=(_,_)=>{int i=Array.IndexOf((Array)rows,grid.SelectedItem);if(i>=0)detail.Text=JsonSerializer.Serialize(entries[i],new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});};
 var copy=Btn("全警告の調査情報をコピー",()=>Clipboard.SetText(JsonSerializer.Serialize(entries,new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping})));
 DockPanel.SetDock(copy,Dock.Bottom);panel.Children.Add(copy);DockPanel.SetDock(detail,Dock.Bottom);panel.Children.Add(detail);panel.Children.Add(grid);
 new Window{Title="学習警告一覧",Width=1100,Height=600,Owner=this,Content=panel}.ShowDialog();
 }catch(Exception){MessageBox.Show("警告履歴の表示に失敗しました");}
 }));
 buttons.Children.Add(Btn("モデル詳細・学習履歴",async ()=>{
 try{
 using var proc=Process.Start(TrainingCommand("details",name.Text))!;
 var output=proc.StandardOutput.ReadToEndAsync();var err=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 if(proc.ExitCode!=0){MessageBox.Show("学習統計を取得できませんでした");return;}
 using var doc=JsonDocument.Parse(await output);var e=doc.RootElement;var st=Get(e,"status");
 var tabs=new TabControl();var overview=new StackPanel{Margin=new Thickness(16)};
 overview.Children.Add(Text($"モデル：{name.Text}",20));
 overview.Children.Add(Text($"世代：{Str(st,"version")} / 累計学習ステップ：{Str(st,"total_steps")}"));
 overview.Children.Add(Text($"記録済みラン：{Str(e,"runs")} / 勝利：{Str(e,"wins")} / 判断回数：{Str(e,"steps")}"));
 var runs=Get(e,"runs").GetInt32();var wins=Get(e,"wins").GetInt32();
 overview.Children.Add(Text("記録済みラン勝率："+(runs>0?((double)wins/runs).ToString("P1"):"未記録")));
 overview.Children.Add(Text($"累計ラン所要時間（並列分を合算）：{Get(e,"seconds").GetDouble()/3600:F2} 時間 / 異常ラン：{Str(e,"errors")}"));
 overview.Children.Add(Text("詳細統計は機能追加後の正常終了ランのみ。学習に採用されたサンプル数とは異なります。"));
 var sessions=Arr(Get(e,"sessions")).ToArray();
 var recordedAsc=sessions.Where(x=>Get(x,"ascension").ValueKind==JsonValueKind.Number).Select(x=>"A"+Str(x,"ascension")).Distinct().ToArray();overview.Children.Add(Text("記録済み学習難易度："+(recordedAsc.Length>0?string.Join(" / ",recordedAsc):"未記録（旧モデルはA0）")));
 overview.Children.Add(Text(sessions.Length==0?"累計実行時間：未記録":$"累計実行時間（記録開始以降）：{Get(e,"elapsed_total").GetDouble()/3600:F2} 時間 / 実行回数：{sessions.Length}"));
 tabs.Items.Add(Tab("基本情報",overview));
 tabs.Items.Add(Tab("実行履歴",MakeGrid(sessions.Reverse().Select(x=>{
 double Number(string k)=>Get(x,k).ValueKind==JsonValueKind.Number?Get(x,k).GetDouble():0;
 var elapsed=Number("elapsed");var delta=Math.Max(0,Number("total_steps")-Number("baseline"));var d=TimeSpan.FromSeconds(elapsed);
 return new{学習難易度=Get(x,"ascension").ValueKind==JsonValueKind.Number?"A"+Str(x,"ascension"):"未記録",開始日時=Str(x,"started_at"),終了日時=Str(x,"ended_at"),実行時間=$"{(long)d.TotalHours:00}:{d.Minutes:00}:{d.Seconds:00}",目標ステップ=Number("requested"),追加ステップ=delta,平均速度=Math.Round(delta/Math.Max(1,elapsed),2),異常回数=Str(x,"errors"),終了理由=Str(x,"reason")};
 }).ToArray())));
 tabs.Items.Add(Tab("学習履歴",MakeGrid(Arr(Get(e,"history")).Select(x=>new{世代=Str(x,"version"),累計=Str(x,"total_steps"),ラン数=Str(x,"run_episodes"),勝率=Str(x,"run_win_rate"),平均到達階=Str(x,"run_floor_mean"),判断速度=Str(x,"sps")}).ToArray())));
 var cardRows=Arr(Get(e,"cards")).ToArray();
 double? CardPercent(int count,long total)=>total>0?Math.Round(100.0*count/total,2):(double?)null;
 long CardTotal(string key)=>cardRows.Sum(x=>(long)Get(x,key).GetInt32());
 var playTotal=CardTotal("plays");var gainTotal=CardTotal("gained");var removeTotal=CardTotal("removed");var upgradeTotal=CardTotal("upgrades");
 tabs.Items.Add(Tab("カード",MakeGrid(cardRows.Select(x=>new{名称=Localized("cards",Str(x,"id"),"title"),提示=Get(x,"offered").GetInt32(),報酬選択=Get(x,"picked").GetInt32(),報酬選択率_pct=CardPercent(Get(x,"picked").GetInt32(),Get(x,"offered").GetInt32()),使用選択=Get(x,"plays").GetInt32(),使用構成比_pct=CardPercent(Get(x,"plays").GetInt32(),playTotal),増加=Get(x,"gained").GetInt32(),増加構成比_pct=CardPercent(Get(x,"gained").GetInt32(),gainTotal),減少=Get(x,"removed").GetInt32(),減少構成比_pct=CardPercent(Get(x,"removed").GetInt32(),removeTotal),強化増分=Get(x,"upgrades").GetInt32(),強化構成比_pct=CardPercent(Get(x,"upgrades").GetInt32(),upgradeTotal),ID=Str(x,"id")}).ToArray())));
 var battleRows=Arr(Get(e,"battles")).ToArray();
 var battleLosses=battleRows.Sum(x=>(long)Get(x,"losses").GetInt32());
 var battlePanel=new DockPanel();
 var battleNote=Text("戦闘記録対象ラン数："+Str(e,"battle_runs")+"（機能追加後の学習のみ。敗北率は勝敗確定戦闘が分母）");
 DockPanel.SetDock(battleNote,Dock.Top);battlePanel.Children.Add(battleNote);
 battlePanel.Children.Add(MakeGrid(battleRows.Select(x=>new{敵編成=string.Join(" + ",Str(x,"id").Split(" + ").Select(id=>Localized("monsters",id,"title"))),章=Get(x,"act").GetInt32(),遭遇=Get(x,"encounters").GetInt32(),勝利=Get(x,"wins").GetInt32(),敗北=Get(x,"losses").GetInt32(),結果不明=Get(x,"unknown").GetInt32(),敗北率_pct=CardPercent(Get(x,"losses").GetInt32(),(long)Get(x,"wins").GetInt32()+Get(x,"losses").GetInt32()),敗因構成比_pct=CardPercent(Get(x,"losses").GetInt32(),battleLosses),開始時平均HP=Math.Round((double)Get(x,"start_hp_sum").GetInt32()/Math.Max(1,Get(x,"encounters").GetInt32()),2),ID=Str(x,"id")}).OrderByDescending(x=>x.敗北率_pct).ToArray()));
 tabs.Items.Add(Tab("敵・戦闘",battlePanel));
 tabs.Items.Add(Tab("レリック",MakeGrid(Arr(Get(e,"relics")).Select(x=>new{名称=Localized("relic",Str(x,"id"),"title"),取得観測=Get(x,"gained").GetInt32(),古代人提示=Get(x,"offered").GetInt32(),古代人選択=Get(x,"picked").GetInt32(),ID=Str(x,"id")}).ToArray())));
 tabs.Items.Add(Tab("行動・イベント",MakeGrid(Arr(Get(e,"choices")).Select(x=>new{行動=ActionLabel(Str(x,"id")),回数=Get(x,"count").GetInt32(),調査用ID=Str(x,"id")}).ToArray())));
 var modelName=name.Text;
 var historyWindow=new Window{Title="モデル詳細・学習履歴",Width=1100,Height=650,Owner=this};
 var historyPanel=new DockPanel();
 var exportButton=Btn("分析レポート出力",async ()=>{
 var dialog=new Microsoft.Win32.SaveFileDialog{Title="学習分析レポートを保存",Filter="JSONレポート (*.json)|*.json",FileName=$"AIDefect-training-{modelName}-{DateTime.Now:yyyyMMdd-HHmmss}.json",AddExtension=true,DefaultExt=".json"};
 if(dialog.ShowDialog(historyWindow)!=true)return;
 var stage=Text("学習記録を取得・集計中",16);var detail=Text("処理中…（件数を取得できない工程）");
 var bar=new ProgressBar{Minimum=0,Maximum=100,IsIndeterminate=true,Height=22,Margin=new Thickness(0,12,0,8)};
 var elapsed=Text("経過時間：00:00:00");var clock=Stopwatch.StartNew();
 var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
 timer.Tick+=(_,_)=>elapsed.Text="経過時間："+clock.Elapsed.ToString(@"hh\:mm\:ss");
 var panel=new StackPanel{Margin=new Thickness(24)};panel.Children.Add(stage);panel.Children.Add(bar);panel.Children.Add(detail);panel.Children.Add(elapsed);
 var w=new Window{Title="学習分析レポート出力中",Owner=historyWindow,Width=480,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel};
 bool done=false;Exception? failure=null;int count=0;
 w.Closing+=(_,args)=>{if(!done)args.Cancel=true;};
 IProgress<(int n,int total)> progress=new Progress<(int n,int total)>(v=>{if(done)return;stage.Text="日本語辞書を作成中";bar.IsIndeterminate=false;bar.Value=v.total==0?100:100.0*v.n/v.total;detail.Text=$"{v.n:N0} / {v.total:N0} 件（{bar.Value:F1}%）";});
 w.Loaded+=async (_,_)=>{
 timer.Start();
 try{
 using var process=Process.Start(TrainingCommand("report",modelName))!;
 var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();await process.WaitForExitAsync();
 if(process.ExitCode!=0){var error=await stderr;var message=error.Contains("invalid choice")&&error.Contains("report")?"WSL側の学習管理プログラムが古い状態です。AIDefectを終了し、AIDefect.batで更新してください。":error.Contains("BlockingIOError")?"対象モデルの学習を停止してから再実行してください。":"学習レポートの取得に失敗しました。";throw new Exception(message+"\n"+error);}
 var raw=await stdout;
 await Task.Run(()=>{
 using var reportDoc=JsonDocument.Parse(raw);var data=reportDoc.RootElement;var summary=Get(data,"summary");
 count=Arr(Get(data,"runs")).Count();
 var cards=Arr(Get(summary,"cards")).ToArray();var relics=Arr(Get(summary,"relics")).ToArray();var enemies=Arr(Get(summary,"battles")).SelectMany(x=>Str(x,"id").Split(" + ")).Distinct().ToArray();
 int total=cards.Length+relics.Length+enemies.Length,n=0;
 var cardDict=new Dictionary<string,object>();var relicDict=new Dictionary<string,object>();var enemyDict=new Dictionary<string,string>();
 foreach(var x in cards){var id=Str(x,"id");cardDict[id]=new{名称=Localized("cards",id,"title"),効果=Localized("cards",id,"description")};progress.Report((++n,total));}
 foreach(var x in relics){var id=Str(x,"id");relicDict[id]=new{名称=Localized("relic",id,"title"),効果=Localized("relic",id,"description")};progress.Report((++n,total));}
 foreach(var id in enemies){enemyDict[id]=Localized("monsters",id,"title");progress.Report((++n,total));}
 w.Dispatcher.Invoke(()=>{stage.Text="JSONファイルを保存中";bar.IsIndeterminate=true;detail.Text="処理中…";});
 var temp=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{using(var stream=System.IO.File.Create(temp)){JsonSerializer.Serialize(stream,new{形式="AIDefect学習分析レポート v1",モデル=modelName,出力日時=DateTimeOffset.Now,カード辞書=cardDict,レリック辞書=relicDict,敵辞書=enemyDict,学習データ=data},new JsonSerializerOptions{WriteIndented=true,Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping});}System.IO.File.Move(temp,dialog.FileName,true);}finally{if(System.IO.File.Exists(temp))System.IO.File.Delete(temp);}
 });
 }catch(Exception ex){failure=ex;}finally{timer.Stop();done=true;w.Close();}
 };
 w.ShowDialog();
 if(failure!=null)MessageBox.Show(historyWindow,"出力に失敗しました。\n"+failure.Message);else MessageBox.Show(historyWindow,$"学習分析レポートを保存しました。\n記録ラン数：{count:N0}\n所要時間：{clock.Elapsed:hh\\:mm\\:ss}\n{dialog.FileName}");
 });
 DockPanel.SetDock(exportButton,Dock.Bottom);historyPanel.Children.Add(exportButton);historyPanel.Children.Add(tabs);historyWindow.Content=historyPanel;historyWindow.ShowDialog();
 }catch(Exception){MessageBox.Show("学習統計の表示に失敗しました");}
 }));
 ch.SelectionChanged+=(_,_)=>{bool supported=ch.SelectedIndex>=0&&ids[ch.SelectedIndex]=="HINAMORI";start.IsEnabled=supported;settings.IsEnabled=supported;support.Text=supported?"学習対応済み":"このキャラクターの学習処理は未対応です";};
 DockPanel.SetDock(info,Dock.Top);execution.Children.Add(info);execution.Children.Add(log);DockPanel.SetDock(buttons,Dock.Bottom);root.Children.Add(buttons);root.Children.Add(pages);
 }
 void Measure(){
 var p=Page("計測条件設定");var ch=Characters();var asc=Choice(Enumerable.Range(0,11).Select(i=>i.ToString()),10);var device=Choice(new[]{"cpu","cuda"});var runs=new TextBox{Text="100"};var model=new TextBox();
 var basic=new StackPanel{Margin=new Thickness(12)};var settings=new StackPanel{Margin=new Thickness(12)};
 var pages=new TabControl();pages.Items.Add(Tab("基本設定",new ScrollViewer{Content=basic,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));pages.Items.Add(Tab("モデル設定",new ScrollViewer{Content=settings,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
 Field(basic,"キャラクター",ch);Field(basic,"アセンション",asc);Field(basic,"ラン回数",runs);Field(basic,"デバイス",device);var seedMode=Choice(new[]{"ランダムシード（新規）","固定シード（従来）","シード識別子指定"});var seedPrefix=new TextBox{IsEnabled=false};Field(basic,"シード方式",seedMode);Field(basic,"シード識別子（再計測用）",seedPrefix);seedMode.SelectionChanged+=(_,_)=>seedPrefix.IsEnabled=seedMode.SelectedIndex==2;
 var mode=Choice(new[]{"学習済みモデル","既定モデル","ランダムAI","モデルファイル指定"});Field(settings,"AI方式",mode);
 var family=Choice(new[]{"保存済みモデルを読み込む"});Field(settings,"保存済みモデル",family);
 var saved=Choice(new[]{"バージョンを読み込む"});Field(settings,"バージョン",saved);Field(settings,"モデルのWSLパス（ファイル指定時）",model);var paths=new List<string>();
 var groups=new List<JsonElement[]>();
 var hint=Text("");settings.Children.Add(hint);
 string FamilyName(JsonElement e){var parts=Str(e,"path").Split('/');return parts.Length>=3&&parts[^2]=="checkpoints"?parts[^3]:parts.Length>=2?parts[^2]:Str(e,"name");}
 long Number(JsonElement e,string key)=>long.TryParse(Str(e,key),out var v)?v:-1;
 long FamilyVersion(string name){var m=System.Text.RegularExpressions.Regex.Match(name,@"(?:^|[-_])v(\d+)(?:[-_]+A\d+)?$",System.Text.RegularExpressions.RegexOptions.IgnoreCase);return m.Success&&long.TryParse(m.Groups[1].Value,out var v)?v:0;}
 void SelectVersions(){
 var rows=family.SelectedIndex>=0&&family.SelectedIndex<groups.Count?groups[family.SelectedIndex]:Array.Empty<JsonElement>();
 paths=rows.Select(e=>Str(e,"path")).ToList();
 saved.ItemsSource=rows.Select(e=>$"Ver.{Str(e,"version")} / {Str(e,"total_steps")} ステップ"+(Str(e,"path").EndsWith("/latest.pt",StringComparison.Ordinal)?"（最新）":"（保存世代）")).ToArray();
 saved.SelectedIndex=paths.Count>0?0:-1;
 }
 family.SelectionChanged+=(_,_)=>SelectVersions();
 var refresh=Btn("モデル一覧更新",async ()=>{if(busy)return;busy=true;try{using var proc=Process.Start(TrainingCommand("models"))!;var output=proc.StandardOutput.ReadToEndAsync();var error=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();if(proc.ExitCode!=0)throw new Exception(await error);using var doc=JsonDocument.Parse(await output);
 var ordered=Arr(doc.RootElement.Clone()).GroupBy(FamilyName).OrderByDescending(g=>FamilyVersion(g.Key)).ThenByDescending(g=>g.Key,StringComparer.OrdinalIgnoreCase).ToArray();
 groups=ordered.Select(g=>g.OrderByDescending(e=>Str(e,"path").EndsWith("/latest.pt",StringComparison.Ordinal)).ThenByDescending(e=>Number(e,"version")).ThenByDescending(e=>Number(e,"total_steps")).ToArray()).ToList();
 family.ItemsSource=ordered.Select(g=>g.Key).ToArray();family.SelectedIndex=groups.Count>0?0:-1;SelectVersions();
 }catch(Exception ex){hint.Text=ex.Message;}finally{busy=false;}});settings.Children.Add(refresh);

 bool changing=false;
 bool IsHina()=>ids[ch.SelectedIndex]=="HINAMORI";
 string Mode()=>mode.SelectedItem?.ToString()??"";
 void UpdateMode(){
 bool savedMode=Mode()=="学習済みモデル",random=Mode()=="ランダムAI";
 family.IsEnabled=saved.IsEnabled=refresh.IsEnabled=savedMode;device.IsEnabled=!random;model.IsEnabled=Mode()=="モデルファイル指定";if(random)device.SelectedIndex=0;
 hint.Text=savedMode?"保存済みの学習モデルを選択してください。":random?"ランダムAI（CPU）":Mode()=="既定モデル"?(IsHina()?"アイアンクラッドの既定モデルを転用します。":"キャラクターの既定モデルを使用します。"):"信頼できるチェックポイントのWSLパスを指定してください。";
 }
 void ConfigureModes(){
 changing=true;
 try{mode.ItemsSource=IsHina()?new[]{"学習済みモデル","既定モデル","ランダムAI","モデルファイル指定"}:ids[ch.SelectedIndex] is "IRONCLAD" or "NECROBINDER"?new[]{"既定モデル","モデルファイル指定"}:new[]{"モデルファイル指定"};mode.SelectedIndex=0;}finally{changing=false;}
 UpdateMode();if(saved.IsEnabled&&groups.Count==0)refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
 }
 ch.SelectionChanged+=(_,_)=>ConfigureModes();
 mode.SelectionChanged+=(_,_)=>{if(changing)return;UpdateMode();if(saved.IsEnabled&&groups.Count==0)refresh.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));};
 p.Dispatcher.BeginInvoke(new Action(ConfigureModes),System.Windows.Threading.DispatcherPriority.Loaded);
 var experiment=new StackPanel{Margin=new Thickness(12)};
 var enablePriority=new CheckBox{Content="指定カード優先取得を有効にする"};
 experiment.Children.Add(enablePriority);
 var cap=Choice(new[]{"制限なし","1枚まで","2枚まで","3枚まで"});Field(experiment,"1種類あたりの報酬取得上限",cap);
 var until=Choice(new[]{"第1章のみ","第2章まで","全章"},2);Field(experiment,"優先取得する章",until);
 var checks=Locale("cards").Where(x=>x.Key.StartsWith("HINAMORIMOD-")&&x.Key.EndsWith(".title")).ToDictionary(x=>x.Key[..^6],x=>new CheckBox{Content=x.Value,ToolTip=Localized("cards",x.Key[..^6],"description"),Margin=new Thickness(0,3,0,3)});
 void SelectSet(params string[] keys){foreach(var pair in checks)if(keys.Contains(pair.Key.Replace("HINAMORIMOD-","").Replace("_MOMO","")))pair.Value.IsChecked=true;}
 var chant=new[]{"KIDO_PRODIGY","DEVOTED_HEART","CRAWLING_ROPE","DESIRE_TO_HELP","LIE"};
 experiment.Children.Add(Btn("詠唱獲得軸",()=>SelectSet(chant)));
 experiment.Children.Add(Btn("鬼道軸",()=>{SelectSet(chant.Concat(new[]{"KIDO_APPLICATION","FULL_INCANTATION","RESOLUTE_ACTION","ALLIED_RESCUE","KIDO_PRACTICE"}).ToArray());foreach(var c in checks.Values)if(c.Content?.ToString()?.StartsWith("破道の")==true||c.Content?.ToString()?.StartsWith("縛道の")==true)c.IsChecked=true;}));
 experiment.Children.Add(Btn("火傷軸",()=>SelectSet("AS_A_LIEUTENANT","FLAME_EXPLOSION","TOBIUME_SUPPORT","TOBIUME_BLAZING_FLAME","TOBIUME_FOLLOW_UP_STRIKE","ABOLISHING_FLAMES","CRAWLING_FLAME","UNHEALED_WOUNDS")));
 experiment.Children.Add(Btn("火種軸",()=>SelectSet("ORCHESTRATED_TRAGEDY","FLAME_RESTRAINT","ENTANGLED_FEELINGS","BLADE_OF_FURY","FALSE_TRUTH")));
 experiment.Children.Add(Btn("全解除",()=>{foreach(var c in checks.Values)c.IsChecked=false;}));
 foreach(var c in checks.Values)experiment.Children.Add(c);
 pages.Items.Add(Tab("優先取得設定",new ScrollViewer{Content=experiment,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
 var status=Text("待機中");var log=new TextBox{IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};Button? start=null;
 start=Btn("計測開始",async ()=>{if(busy)return;if(!int.TryParse(runs.Text,out var n)||n<1||n>100000){MessageBox.Show("ラン回数は1〜100000");return;}string selected="";
 if(Mode()=="学習済みモデル"){if(saved.SelectedIndex<0||saved.SelectedIndex>=paths.Count){MessageBox.Show("保存済みモデルを選択してください");pages.SelectedIndex=1;return;}selected=paths[saved.SelectedIndex];}
 else if(Mode()=="モデルファイル指定"){selected=model.Text.Trim();if(string.IsNullOrWhiteSpace(selected)){MessageBox.Show("モデルのWSLパスを指定してください");pages.SelectedIndex=1;return;}}
 else if(Mode()=="既定モデル"&&IsHina())selected="@transfer";
 var prefix=seedMode.SelectedIndex==0?"R"+Guid.NewGuid().ToString("N").Substring(0,9).ToUpperInvariant():seedMode.SelectedIndex==1?(IsHina()?"HINATRANS":"TEST"):seedPrefix.Text.Trim().ToUpperInvariant();
 if(!System.Text.RegularExpressions.Regex.IsMatch(prefix,@"^[A-Z0-9]{1,12}$")){MessageBox.Show("シード識別子は英数字1〜12文字で指定してください");return;}
 var priorityCards=checks.Where(x=>x.Value.IsChecked==true).Select(x=>x.Key).ToArray();
 if(enablePriority.IsChecked==true&&(!IsHina()||Mode()=="ランダムAI"||priorityCards.Length==0)){MessageBox.Show("雛森のモデルと対象カードを選択してください");return;}
 var priorityJson=enablePriority.IsChecked==true?JsonSerializer.Serialize(new{cards=priorityCards,limit=cap.SelectedIndex,chapter=until.SelectedIndex+1}):"{}";
 experiment.IsEnabled=false;
 seedPrefix.Text=prefix;seedMode.IsEnabled=seedPrefix.IsEnabled=false;
 busy=true;start!.IsEnabled=false;ch.IsEnabled=false;mode.IsEnabled=family.IsEnabled=saved.IsEnabled=refresh.IsEnabled=asc.IsEnabled=runs.IsEnabled=device.IsEnabled=model.IsEnabled=false;log.Clear();status.Text="計測中";pages.SelectedIndex=3;
 try{using var proc=new Process{StartInfo=Command("run",ids[ch.SelectedIndex],asc.Text,n.ToString(),device.Text,selected,prefix,priorityJson)};void Append(string? s){if(s!=null)Dispatcher.BeginInvoke(new Action(()=>{log.AppendText(s+Environment.NewLine);log.ScrollToEnd();}));}proc.OutputDataReceived+=(_,e)=>Append(e.Data);proc.ErrorDataReceived+=(_,e)=>Append(e.Data);proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();await proc.WaitForExitAsync();status.Text=proc.ExitCode==0?"完了":"エラー "+proc.ExitCode;}catch(Exception ex){status.Text=ex.Message;}finally{busy=false;start.IsEnabled=true;ch.IsEnabled=asc.IsEnabled=runs.IsEnabled=mode.IsEnabled=true;experiment.IsEnabled=true;seedMode.IsEnabled=true;seedPrefix.IsEnabled=seedMode.SelectedIndex==2;UpdateMode();}});
 pages.Items.Add(Tab("実行ログ",log));var footer=new StackPanel();footer.Children.Add(start);footer.Children.Add(status);footer.Children.Add(Btn("結果確認へ",()=>{if(!busy)Results();}));DockPanel.SetDock(footer,Dock.Bottom);root.Children.Add(footer);root.Children.Add(pages);
 }
 static JsonElement Get(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)?v:default;
 static string Str(JsonElement e,string key){var v=Get(e,key);return v.ValueKind==JsonValueKind.Undefined?"不明":v.ToString();}
 static bool Win(JsonElement e)=>Get(e,"win").ValueKind==JsonValueKind.True;
 static IEnumerable<JsonElement> Arr(JsonElement e)=>e.ValueKind==JsonValueKind.Array?e.EnumerateArray().ToArray():Array.Empty<JsonElement>();
 static DataGrid MakeGrid(object rows){
 var grid=new DataGrid{AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false};
 grid.AutoGeneratingColumn+=(_,e)=>{
 if(e.PropertyName.EndsWith("_pct",StringComparison.Ordinal)&&e.Column is DataGridBoundColumn column){
 column.Header=e.PropertyName.Substring(0,e.PropertyName.Length-4)+" (%)";
 column.Binding=new System.Windows.Data.Binding(e.PropertyName){StringFormat="0.00'%'",TargetNullValue="-"};
 column.SortMemberPath=e.PropertyName;
 column.CanUserSort=true;
 }
 };
 grid.ItemsSource=(System.Collections.IEnumerable)rows;
 return grid;
 }
 static TabItem Tab(string name,object content)=>new(){Header=name,Content=content};
 static readonly Dictionary<string,Dictionary<string,string>> Localization=new();
 static Dictionary<string,string> Locale(string file){
 if(Localization.TryGetValue(file,out var cached))return cached;
 var result=new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
 var dir=new System.IO.DirectoryInfo(AppContext.BaseDirectory);
 while(dir!=null&&!System.IO.Directory.Exists(System.IO.Path.Combine(dir.FullName,"localization","Base")))dir=dir.Parent;
 if(dir!=null)foreach(var source in new[]{"Base","HinamoriMod"}){
 var path=System.IO.Path.Combine(dir.FullName,"localization",source,file+".json");
 if(!System.IO.File.Exists(path))continue;
 try{var data=JsonSerializer.Deserialize<Dictionary<string,string>>(System.IO.File.ReadAllText(path));if(data!=null)foreach(var pair in data)result[pair.Key]=pair.Value;}
 catch(Exception ex){Debug.WriteLine($"Localization: {path}: {ex.Message}");}
 }
 return Localization[file]=result;
 }
 static string Localized(string field,string id,string suffix){
 var files=field=="cards"?new[]{"cards"}:field=="relic"?new[]{"relics"}:field=="monsters"?new[]{"monsters"}:field=="encounters"?new[]{"encounters","monsters"}:new[]{"ancients","relics","events","cards"};
 var keys=new List<string>{id};var dot=id.IndexOf('.');if(dot>=0)keys.Add(id[(dot+1)..]);
 foreach(var file in files)foreach(var key in keys)if(Locale(file).TryGetValue(key+"."+suffix,out var value))return value;
 return suffix=="title"?id:"";
 }
 static DataGrid LocalizedGrid(object rows,string field){
 var grid=MakeGrid(rows);
 grid.AutoGeneratingColumn+=(_,e)=>{if((e.PropertyName=="選択率"||e.PropertyName=="選択ラン勝率"||e.PropertyName=="該当ラン勝率")&&e.Column is DataGridBoundColumn column){column.Binding=new System.Windows.Data.Binding(e.PropertyName){StringFormat="P1",TargetNullValue="-"};column.SortMemberPath=e.PropertyName;column.CanUserSort=true;}};
 grid.Sorting+=(_,e)=>{
 var key=e.Column.SortMemberPath;
 if(key!="選択率"&&key!="選択ラン勝率")return;
 e.Handled=true;
 var direction=e.Column.SortDirection==System.ComponentModel.ListSortDirection.Ascending?System.ComponentModel.ListSortDirection.Descending:System.ComponentModel.ListSortDirection.Ascending;
 var view=System.Windows.Data.CollectionViewSource.GetDefaultView(grid.ItemsSource);
 using(view.DeferRefresh()){view.SortDescriptions.Clear();view.SortDescriptions.Add(new System.ComponentModel.SortDescription(key,direction));}
 foreach(var col in grid.Columns)col.SortDirection=null;
 e.Column.SortDirection=direction;
 };
 grid.LoadingRow+=(_,e)=>{
 var id=e.Row.Item.GetType().GetProperty("ID")?.GetValue(e.Row.Item)?.ToString()??"";
 var desc=Localized(field,id,"description");
 e.Row.ToolTip=string.IsNullOrEmpty(desc)?id:System.Text.RegularExpressions.Regex.Replace(desc,@"\[/?[a-zA-Z_]+(?:=[^\]]+)?\]","")+"\n（数値変数は原文のまま）\n"+id;
 };
 return grid;
 }
 static DataGrid AncientItems(IEnumerable<JsonElement> rows){
 var stats=new Dictionary<(int act,string ancient,string id),int[]>();
 foreach(var r in rows){
 var obj=Get(r,"ancient");if(obj.ValueKind!=JsonValueKind.Object)continue;
 foreach(var item in obj.EnumerateObject()){
 if(item.Name.StartsWith("_"))continue;
 var v=Arr(item.Value).ToArray();if(v.Length!=6||v.Any(x=>x.ValueKind!=JsonValueKind.Number))continue;
 var parts=item.Name.Split('|',2);var id=parts[^1];var ancient=parts.Length==2?parts[0]:"";
 for(int act=0;act<3;act++){
 int offered=v[act].GetInt32(),picked=v[act+3].GetInt32();if(offered==0&&picked==0)continue;
 var key=(act+1,ancient,id);if(!stats.TryGetValue(key,out var st))stats[key]=st=new int[4];
 st[0]+=offered;st[1]+=picked;if(picked>0){st[2]++;if(Win(r))st[3]++;}
 }
 }}
 return LocalizedGrid(stats.OrderBy(x=>x.Key.act).ThenBy(x=>x.Key.ancient).ThenByDescending(x=>x.Value[1]).Select(x=>new{章=x.Key.act,古代人=string.IsNullOrEmpty(x.Key.ancient)?"未記録":Localized("ancient",x.Key.ancient,"title"),名称=Localized("relic",x.Key.id,"title"),提示=x.Value[0],選択=x.Value[1],選択率=x.Value[0]>0?(double?)x.Value[1]/x.Value[0]:null,選択ラン勝率=x.Value[2]>0?(double?)x.Value[3]/x.Value[2]:null,選択ラン数=x.Value[2],ID=x.Key.id}).ToArray(),"relic");
 }
 static DataGrid Items(IEnumerable<JsonElement> rows,string field){
 var stats=new Dictionary<string,int[]>();foreach(var r in rows){var obj=Get(r,field);if(obj.ValueKind!=JsonValueKind.Object)continue;foreach(var item in obj.EnumerateObject()){if(item.Name.StartsWith("_"))continue;var v=Arr(item.Value).ToArray();if(v.Length!=6||v.Any(x=>x.ValueKind!=JsonValueKind.Number))continue;int offered=v.Take(3).Sum(x=>x.GetInt32()),picked=v.Skip(3).Sum(x=>x.GetInt32());if(!stats.TryGetValue(item.Name,out var s))stats[item.Name]=s=new int[4];s[0]+=offered;s[1]+=picked;if(picked>0){s[2]++;if(Win(r))s[3]++;}}}
 if(field=="relic")return LocalizedGrid(stats.OrderByDescending(x=>x.Value[0]).Select(x=>new{名称=Localized(field,x.Key,"title"),出現=x.Value[0],明示スキップ=x.Value[1],ID=x.Key}).ToArray(),field);
 return LocalizedGrid(stats.OrderByDescending(x=>x.Value[1]).Select(x=>new{名称=Localized(field,x.Key,"title"),提示=x.Value[0],選択=x.Value[1],選択率=x.Value[0]>0?(double?)x.Value[1]/x.Value[0]:null,選択ラン勝率=x.Value[2]>0?(double?)x.Value[3]/x.Value[2]:null,選択ラン数=x.Value[2],ID=x.Key}).ToArray(),field);
 }
 static string BatchLabel(JsonElement b){
 var date=DateTimeOffset.TryParse(Str(b,"created"),out var dt)?dt.ToOffset(TimeSpan.FromHours(9)).ToString("MM/dd HH:mm"):Str(b,"created");
 var rows=Arr(Get(b,"rows")).ToArray();var wins=rows.Count(Win);
 return $"{date}　A{Str(b,"asc")}　{rows.Length}ラン・{wins}勝";
 }
 static StackPanel Overview(JsonElement[] rows){
 var p=new StackPanel{Margin=new Thickness(16)};int wins=rows.Count(Win),loss=rows.Count(x=>Get(x,"win").ValueKind==JsonValueKind.False);
 var cards=new System.Windows.Controls.Primitives.UniformGrid{Columns=4};
 foreach(var item in new[]{("ラン回数",rows.Length.ToString()),("勝利",wins.ToString()),("敗北",loss.ToString()),("勝率",wins+loss>0?((double)wins/(wins+loss)).ToString("P1"):"-")}){
 var card=new StackPanel{Margin=new Thickness(8),Background=Brushes.WhiteSmoke};card.Children.Add(Text(item.Item1));card.Children.Add(Text(item.Item2,32));cards.Children.Add(card);}
 p.Children.Add(cards);p.Children.Add(Text("アセンション別の勝率",20));
 foreach(var group in rows.GroupBy(r=>Str(r,"asc")).OrderBy(g=>int.TryParse(g.Key,out var a)?a:99)){
 int n=group.Count(r=>Get(r,"win").ValueKind is JsonValueKind.True or JsonValueKind.False),w=group.Count(Win);double rate=n>0?100.0*w/n:0;
 p.Children.Add(Text($"A{group.Key}　{w}/{n}勝　{rate:F1}%"));p.Children.Add(new ProgressBar{Minimum=0,Maximum=100,Value=rate,Height=16,Margin=new Thickness(0,0,0,10)});}
 if(rows.Length==0)p.Children.Add(Text("計測データなし"));
 if(rows.Select(r=>Str(r,"asc")).Distinct().Count()>1)p.Children.Add(Text("※ 異なるアセンションを合算しています。比較には個別の勝率を使用してください。"));
 return p;
 }
 static DataGrid Inventory(JsonElement[] rows,string key,string field){
 var stats=new Dictionary<string,int[]>();
 foreach(var r in rows){var obj=Get(r,key);if(obj.ValueKind!=JsonValueKind.Object)continue;foreach(var item in obj.EnumerateObject()){if(!item.Value.TryGetInt32(out var count))continue;if(!stats.TryGetValue(item.Name,out var s))stats[item.Name]=s=new int[3];s[0]+=count;s[1]++;if(Win(r))s[2]++;}}
 return LocalizedGrid(stats.OrderByDescending(x=>x.Value[0]).Select(x=>new{名称=Localized(field,x.Key,"title"),合計=x.Value[0],該当ラン数=x.Value[1],該当ラン勝率=x.Value[1]>0?(double?)x.Value[2]/x.Value[1]:null,ID=x.Key}).ToArray(),field);
 }
 static FrameworkElement MeasuredBattles(JsonElement[] rows){
 var counts=new Dictionary<(int act,string room,string id),int[]>();
 int covered=0;
 foreach(var r in rows){
 var cs=Arr(Get(r,"combats")).ToArray();if(cs.Length==0)continue;covered++;
 for(int i=0;i<cs.Length;i++){
 var c=cs[i];var key=(Get(c,"act").GetInt32()+1,Str(c,"room"),Str(c,"encounter"));
 if(!counts.TryGetValue(key,out var v))counts[key]=v=new int[4];
 v[0]++;
 bool last=i==cs.Length-1&&Str(c,"floor")==Str(r,"floor")&&!Win(r);
 if(last&&Get(r,"stuck").ValueKind==JsonValueKind.True)v[3]++;
 else if(last)v[2]++;
 else v[1]++;
 }
 }
 long losses=counts.Values.Sum(v=>(long)v[2]);
 double? P(int n,long d)=>d>0?Math.Round(100.0*n/d,2):(double?)null;
 var panel=new DockPanel();
 var note=Text($"戦闘記録あり：{covered}/{rows.Length}ラン（戦闘履歴のない計測は集計対象外）");
 DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
 var grid=MakeGrid(counts.Select(x=>new{敵編成=Localized("encounters",x.Key.id,"title"),章=x.Key.act,戦闘種別=x.Key.room switch{"Boss"=>"ボス","Elite"=>"エリート","Monster"=>"通常戦闘",_=>"その他"},遭遇=x.Value[0],勝利=x.Value[1],敗北=x.Value[2],結果不明=x.Value[3],敗北率_pct=P(x.Value[2],x.Value[1]+x.Value[2]),敗因構成比_pct=P(x.Value[2],losses),ID=x.Key.id}).OrderByDescending(x=>x.敗北率_pct).ToArray());
 var button=Btn("選択した敵の勝敗分析",()=>{
 var item=grid.SelectedItem;if(item==null)return;
 var id=item.GetType().GetProperty("ID")?.GetValue(item)?.ToString()??"";
 var act=(int)item.GetType().GetProperty("章")!.GetValue(item)!;
 ShowBattleAnalysis(rows,id,act);
 });
 button.IsEnabled=false;grid.SelectionChanged+=(_,_)=>button.IsEnabled=grid.SelectedItem!=null;
 DockPanel.SetDock(button,Dock.Top);panel.Children.Add(button);panel.Children.Add(grid);
 grid.MouseDoubleClick+=(_,_)=>{if(grid.SelectedItem!=null){var item=grid.SelectedItem;ShowBattleAnalysis(rows,item.GetType().GetProperty("ID")?.GetValue(item)?.ToString()??"",(int)item.GetType().GetProperty("章")!.GetValue(item)!);}};
 return panel;
 }
 static void ShowBattleAnalysis(JsonElement[] rows,string id,int act){
 var samples=new List<(JsonElement c,JsonElement r,bool win)>();
 foreach(var r in rows){
 var cs=Arr(Get(r,"combats")).ToArray();
 for(int i=0;i<cs.Length;i++){
 var c=cs[i];if(Str(c,"encounter")!=id||Str(c,"act")!=(act-1).ToString())continue;
 bool lost=i==cs.Length-1&&Str(c,"floor")==Str(r,"floor")&&!Win(r);
 if(lost&&Get(r,"stuck").ValueKind==JsonValueKind.True)continue;
 samples.Add((c,r,!lost));
 }}
 double? Num(JsonElement c,string k)=>Get(c,k).ValueKind==JsonValueKind.Number?Get(c,k).GetDouble():null;
 double? Size(JsonElement c,string k){var v=Get(c,k);return v.ValueKind==JsonValueKind.Array?v.GetArrayLength():Num(c,k);}
 double? Avg(IEnumerable<double?> a){var v=a.Where(x=>x.HasValue).Select(x=>x!.Value).ToArray();return v.Length==0?null:Math.Round(v.Average(),2);}
 double? P(int n,int d)=>d==0?null:Math.Round(100.0*n/d,2);
 double? HpRate(JsonElement c){var h=Num(c,"hp");var m=Num(c,"max_hp");return h.HasValue&&m.HasValue&&m.Value>0?100*h.Value/m.Value:null;}
 string[]? InventoryIds(JsonElement c,string key){
 var v=Get(c,key);
 if(v.ValueKind==JsonValueKind.Array){var a=v.EnumerateArray().ToArray();if(a.All(x=>x.ValueKind==JsonValueKind.String))return a.Select(x=>x.GetString()!).Distinct().ToArray();}
 return null;
 }
 var tabs=new TabControl();
 var overview=new DockPanel();
 var note=Text("戦闘開始時の記録を比較します。結果不明は除外。空欄は未記録。所持時勝率は因果関係を示すものではありません。");
 DockPanel.SetDock(note,Dock.Top);overview.Children.Add(note);
 overview.Children.Add(MakeGrid(new[]{true,false}.Select(w=>{
 var a=samples.Where(x=>x.win==w).ToArray();
 return new{結果=w?"勝利":"敗北",戦闘数=a.Length,平均開始HP=Avg(a.Select(x=>Num(x.c,"hp"))),平均最大HP=Avg(a.Select(x=>Num(x.c,"max_hp"))),開始HP割合_pct=Avg(a.Select(x=>HpRate(x.c))),平均デッキ枚数=Avg(a.Select(x=>Size(x.c,"deck"))),平均レリック数=Avg(a.Select(x=>Size(x.c,"relics"))),平均強化数=Avg(a.Select(x=>Size(x.c,"upgrades")))};
 }).ToArray()));tabs.Items.Add(Tab("勝敗比較",overview));
 foreach(var key in new[]{"deck","relics"}){
 var known=samples.Select(x=>(ids:InventoryIds(x.c,key),win:x.win)).Where(x=>x.ids!=null).ToArray();
 var all=known.SelectMany(x=>x.ids!).Distinct().ToArray();
 var panel=new DockPanel();var info=Text($"個別ID記録あり：{known.Length}/{samples.Count}戦。枚数・個数のみの旧記録は対象外。");
 DockPanel.SetDock(info,Dock.Top);panel.Children.Add(info);
 panel.Children.Add(MakeGrid(all.Select(k=>{
 var owned=known.Where(x=>x.ids!.Contains(k)).ToArray();var absent=known.Where(x=>!x.ids!.Contains(k)).ToArray();
 var a=P(owned.Count(x=>x.win),owned.Length);var b=P(absent.Count(x=>x.win),absent.Length);
 return new{名称=Localized(key=="deck"?"cards":"relic",k.StartsWith("CARD.")?k[5..]:k.StartsWith("RELIC.")?k[6..]:k,"title"),所持戦闘数=owned.Length,所持勝利=owned.Count(x=>x.win),所持敗北=owned.Count(x=>!x.win),所持勝率_pct=a,未所持戦闘数=absent.Length,未所持勝率_pct=b,勝率差=a-b,ID=k};
 }).OrderByDescending(x=>x.所持戦闘数).ToArray()));
 tabs.Items.Add(Tab(key=="deck"?"カード所持比較":"レリック所持比較",panel));
 }
 tabs.Items.Add(Tab("個別戦闘",MakeGrid(samples.Select(x=>new{結果=x.win?"勝利":"敗北",階層=Num(x.c,"floor"),開始HP=Num(x.c,"hp"),最大HP=Num(x.c,"max_hp"),開始HP割合_pct=HpRate(x.c),デッキ枚数=Size(x.c,"deck"),レリック数=Size(x.c,"relics"),シード=Str(x.r,"seed")}).OrderBy(x=>x.結果=="敗北"?0:1).ToArray())));
 var window=new Window{Title=Localized("encounters",id,"title")+" — 勝敗分析",Width=1050,Height=650,Owner=Application.Current.MainWindow,Content=tabs};window.ShowDialog();
 }
 static FrameworkElement CardFilter(DataGrid grid){
 var panel=new DockPanel();
 var check=new CheckBox{Content="雛森専用カードのみ表示",Margin=new Thickness(8),IsChecked=false};
 DockPanel.SetDock(check,Dock.Top);panel.Children.Add(check);panel.Children.Add(grid);
 var view=System.Windows.Data.CollectionViewSource.GetDefaultView(grid.ItemsSource);
 check.Checked+=(_,_)=>{view.Filter=item=>{
 var id=item?.GetType().GetProperty("ID")?.GetValue(item)?.ToString()??"";
 if(id.StartsWith("CARD.",StringComparison.OrdinalIgnoreCase))id=id.Substring(5);
 return id.StartsWith("HINAMORIMOD-",StringComparison.OrdinalIgnoreCase);
 };};
 check.Unchecked+=(_,_)=>{view.Filter=null;};
 return panel;
 }
 static TabControl Stats(JsonElement[] rows){var t=new TabControl();int wins=rows.Count(Win),loss=rows.Count(x=>Get(x,"win").ValueKind==JsonValueKind.False);t.Items.Add(Tab("基本統計",new ScrollViewer{Content=Overview(rows),VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));t.Items.Add(Tab("敵・戦闘",MeasuredBattles(rows)));if(rows.Any(r=>Get(r,"final_cards").ValueKind==JsonValueKind.Object)){t.Items.Add(Tab("最終デッキ",CardFilter(Inventory(rows,"final_cards","cards"))));t.Items.Add(Tab("カード使用回数",CardFilter(Inventory(rows,"card_uses","cards"))));t.Items.Add(Tab("最終所持レリック",Inventory(rows,"final_relics","relic")));return t;}t.Items.Add(Tab("カード",CardFilter(Items(rows,"cards"))));t.Items.Add(Tab("エンシェントレリック",AncientItems(rows)));t.Items.Add(Tab("レリック（出現・スキップ）",Items(rows,"relic")));return t;}
 static double? Score(JsonElement r)=>Get(r,"score").ValueKind==JsonValueKind.Number?Get(r,"score").GetDouble():null;
 UIElement AiPage(string character,string batchId,int asc){
 var panel=new DockPanel();var top=new StackPanel{Margin=new Thickness(8)};DockPanel.SetDock(top,Dock.Top);panel.Children.Add(top);
 top.Children.Add(Text("カード報酬のAI評価（行動確率。勝率ではありません）",18));
 var status=Text("読み込みボタンでリプレイを集計します。旧データは上位候補のみ記録されているため、未記録の評価は集計しません。");
 var tabs=new TabControl();Button? load=null;
 load=Btn("AI評価を読み込む",async ()=>{
 if(busy)return;busy=true;load!.IsEnabled=false;status.Text="読み込み中";
 try{
 using var proc=Process.Start(Command("ai_report",character,batchId))!;
 var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();
 var output=await stdout;var errors=await stderr;if(proc.ExitCode!=0)throw new Exception(errors);
 var line=output.Split('\n').LastOrDefault(x=>x.StartsWith("AI_JSON:"))??throw new Exception("AI評価データなし");
 using var doc=JsonDocument.Parse(line["AI_JSON:".Length..]);
 var rows=Arr(doc.RootElement.Clone()).Where(r=>asc<0||Str(r,"asc")==asc.ToString()).ToArray();
 tabs.Items.Clear();
 var summary=rows.GroupBy(r=>Str(r,"id")).Select(g=>{
 var scores=g.Select(Score).Where(x=>x.HasValue).Select(x=>x!.Value*100).ToArray();
 return new{名称=Localized("cards",g.Key,"title"),提示=g.Count(),評価記録数=scores.Length,平均AI評価=scores.Length>0?Math.Round(scores.Average(),2):(double?)null,最大AI評価=scores.Length>0?Math.Round(scores.Max(),2):(double?)null,最小AI評価=scores.Length>0?Math.Round(scores.Min(),2):(double?)null,選択=g.Count(r=>Get(r,"selected").ValueKind==JsonValueKind.True),ID=g.Key};
 }).OrderByDescending(x=>x.平均AI評価).ToArray();
 DataGrid PercentGrid(object data){var grid=new DataGrid{IsReadOnly=true,CanUserAddRows=false,AutoGenerateColumns=true};grid.AutoGeneratingColumn+=(_,e)=>{if(e.PropertyName.Contains("AI評価")&&e.Column is DataGridBoundColumn col){col.Binding=new System.Windows.Data.Binding(e.PropertyName){StringFormat="0.00'%'",TargetNullValue="-"};col.SortMemberPath=e.PropertyName;col.CanUserSort=true;}};grid.ItemsSource=(System.Collections.IEnumerable)data;return grid;}
 tabs.Items.Add(Tab("カード別評価",PercentGrid(summary)));
 tabs.Items.Add(Tab("個別選択",PercentGrid(rows.Select(r=>new{Seed=Str(r,"seed"),A=Str(r,"asc"),Act=Str(r,"act"),階層=Str(r,"floor"),判断番号=Str(r,"step"),名称=Localized("cards",Str(r,"id"),"title"),AI評価=Score(r)*100,選択=Get(r,"selected").ValueKind==JsonValueKind.True?"○":"",記録=Get(r,"complete").ValueKind==JsonValueKind.True?"全候補":"上位のみ",計測ID=Str(r,"batch")}).ToArray())));
 status.Text=rows.Length==0?"AI評価データなし":$"カード候補 {rows.Length}件 / 評価記録 {rows.Count(r=>Score(r).HasValue)}件。旧リプレイの平均は記録済み候補のみ。"+(string.IsNullOrWhiteSpace(errors)?"":" 一部読み込み警告あり。");
 }catch(Exception ex){status.Text=ex.Message;}finally{busy=false;load.IsEnabled=true;}
 });top.Children.Add(load);top.Children.Add(status);panel.Children.Add(tabs);return panel;
 }
 static FrameworkElement TierView(JsonElement[] rows,int chapter,bool only,bool pooled=false){
 var valid=rows.Where(r=>Get(r,"win").ValueKind is JsonValueKind.True or JsonValueKind.False).Where(r=>Get(r,"stuck").ValueKind!=JsonValueKind.True).Where(r=>Get(r,"cards").ValueKind==JsonValueKind.Object).ToArray();
 var panel=new DockPanel();var note=new StackPanel{Margin=new Thickness(8)};DockPanel.SetDock(note,Dock.Top);panel.Children.Add(note);
 note.Children.Add(Text($"有効なカード報酬記録：{valid.Length}/{rows.Length}ラン。選択率と提示ラン内の勝率差による暫定評価。"));
 note.Children.Add(Text("提示された全カードを評価。勝率差は取得・未取得ラン数に応じて補正します。章別集計でも勝敗はラン全体です。"));
 if(valid.Select(r=>Str(r,"asc")).Distinct().Count()>1||(!pooled&&valid.Select(r=>Str(r,"version")).Distinct().Count()>1)){note.Children.Add(Text("難易度・モデル世代を一つに絞ってください。"));return panel;}
 if(pooled)note.Children.Add(Text($"hinamori-training-v4-A10 全世代統合：{valid.Select(r=>Str(r,"version")).Distinct().Count()}種類の世代表記。全計測をラン単位で合算（同一シードの再計測も含む）。モデル性能やカード仕様の差は補正しません。"));
 var stats=new Dictionary<string,int[]>();
 foreach(var r in valid)foreach(var item in Get(r,"cards").EnumerateObject()){
 if(item.Name.StartsWith("_"))continue;var id=item.Name.StartsWith("CARD.")?item.Name.Substring(5):item.Name;
 if(only&&!id.StartsWith("HINAMORIMOD-",StringComparison.OrdinalIgnoreCase))continue;
 var v=Arr(item.Value).ToArray();if(v.Length!=6||v.Any(x=>x.ValueKind!=JsonValueKind.Number))continue;
 int offered=chapter==0?v.Take(3).Sum(x=>x.GetInt32()):v[chapter-1].GetInt32();
 int picked=chapter==0?v.Skip(3).Sum(x=>x.GetInt32()):v[chapter+2].GetInt32();
 if(offered<=0)continue;
 if(!stats.TryGetValue(id,out var a))stats[id]=a=new int[6];
 a[0]+=offered;a[1]+=picked;if(picked>0){a[2]++;if(Win(r))a[3]++;}else{a[4]++;if(Win(r))a[5]++;}
 }
 double? P(int n,int d)=>d>0?100.0*n/d:null;
 var data=stats.Select(x=>{
 var a=x.Value;var pick=P(a[1],a[0]);var win=P(a[3],a[2]);var skip=P(a[5],a[4]);var diff=win-skip;
 double weight=Math.Min(1.0,Math.Min(a[2],a[4])/10.0);
 double? score=a[0]>0?Math.Round(Math.Clamp(50+0.8*(pick!.Value-50)+0.8*(diff??0)*weight,0,100),2):null;
 var confidence=a[0]>=100?"高":a[0]>=30?"中":a[0]>=10?"低":"参考";
 var comparison=weight>=1?"十分":weight>0?"不足":"比較不可";
 var tier=score is null?"未評価":score>=80?"S":score>=65?"A":score>=45?"B":score>=30?"C":"D";
 return new{Tier=tier,名称=Localized("cards",x.Key,"title"),提示信頼度=confidence,勝率比較=comparison,スコア=score.HasValue?Math.Round(score.Value,2):(double?)null,提示=a[0],選択=a[1],選択率_pct=pick,取得ラン=a[2],取得時勝率_pct=win,未取得ラン=a[4],未取得時勝率_pct=skip,勝率差=diff.HasValue?Math.Round(diff.Value,2):(double?)null,ID=x.Key};
 }).OrderByDescending(x=>x.スコア).ThenBy(x=>x.名称).ToArray();
 note.Children.Add(Text($"提示カード：{data.Length}枚 / 評価済み：{data.Count(x=>x.スコア.HasValue)}枚 / 未評価：{data.Count(x=>!x.スコア.HasValue)}枚（未提示カードは集計対象外）"));
 var tabs=new TabControl();panel.Children.Add(tabs);var board=new StackPanel{Margin=new Thickness(8)};
 foreach(var tier in new[]{"S","A","B","C","D","未評価"}){
 var band=new DockPanel{Margin=new Thickness(0,3,0,3)};
 var label=new TextBlock{Text=tier,Width=65,FontSize=18,FontWeight=FontWeights.Bold,Padding=new Thickness(8),Background=new SolidColorBrush((Color)ColorConverter.ConvertFromString(tier switch{"S"=>"#FF8080","A"=>"#FFBF80","B"=>"#FFE080","C"=>"#D5E88A","D"=>"#9BCE91",_=>"#CCCCCC"})),Foreground=Brushes.Black};
 DockPanel.SetDock(label,Dock.Left);band.Children.Add(label);var wrap=new WrapPanel();
 foreach(var x in data.Where(x=>x.Tier==tier)){
 var card=new Button{Padding=new Thickness(8),Margin=new Thickness(3),Content=Text(x.名称+(x.スコア.HasValue?$"  {x.スコア:F1}":""))};
 card.ToolTip="クリックして評価理由を確認";
 card.Click+=(_,_)=>{
 var a=stats[x.ID];double pick=x.選択率_pct??0;double weight=Math.Min(1.0,Math.Min(a[2],a[4])/10.0);
 double selection=0.8*(pick-50),difference=0.8*((x.取得時勝率_pct-x.未取得時勝率_pct)??0)*weight;
 double raw=50+selection+difference;
 string F(double? n)=>n.HasValue?$"{n.Value:F2}%":"比較不可";
 var lines=new List<string>{$"{x.名称} / Tier {x.Tier} / {x.スコア:F2}点","",
 $"提示：{a[0]}回 / 選択：{a[1]}回（{pick:F2}%）",
 $"取得ラン：{a[2]}（{a[3]}勝） / 勝率：{F(x.取得時勝率_pct)}",
 $"未取得ラン：{a[4]}（{a[5]}勝） / 勝率：{F(x.未取得時勝率_pct)}",
 $"提示信頼度：{x.提示信頼度} / 勝率比較：{x.勝率比較}","",
 "スコアの内訳","基準点：50.00",
 $"選択率による加減点：{selection:+0.00;-0.00;0.00}",
 $"勝率差による加減点：{difference:+0.00;-0.00;0.00}（補正係数 {weight:F2}）",
 $"補正前合計：{raw:F2} → 最終点：{x.スコア:F2}","",
 "評価理由",
 pick<50?"提示された際に選択される割合が50%未満のため減点されています。":"選択率が50%以上のため選択率による減点はありません。",
 weight==0?"取得・未取得の一方に記録がなく、勝率差は評価に反映していません。":difference<0?"取得したランの勝率が未取得ランより低いため減点されています。":difference>0?"取得したランの勝率が未取得ランより高いため加点されています。":"勝率差による加減点はありません。",
 weight>0&&weight<1?"比較ラン数が少ないため勝率差の影響を縮小しています。":"",
 raw<0?"合計が0点未満のため0点に丸めています。":"","章別の提示・選択状況"};
 for(int c=0;c<3;c++){
 int offers=0,picks=0;
 foreach(var run in valid)foreach(var item in Get(run,"cards").EnumerateObject()){
 var id=item.Name.StartsWith("CARD.")?item.Name.Substring(5):item.Name;if(id!=x.ID)continue;
 var v=Arr(item.Value).ToArray();if(v.Length!=6||v.Any(z=>z.ValueKind!=JsonValueKind.Number))continue;
 offers+=v[c].GetInt32();picks+=v[c+3].GetInt32();}
 lines.Add($"{c+1}章：提示 {offers} / 選択 {picks} / 選択率 {F(P(picks,offers))}");
 }
 lines.Add("");lines.Add("注意：章別内訳は全章の記録です。選択率・勝率差はカードの因果的な強さを示しません。AIの使用判断や相性、取得時のデッキ状況はこの集計だけでは特定できません。");
 var dialog=new Window{Title="カード評価理由",Width=660,Height=650,Owner=Window.GetWindow(card),WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=new TextBox{Text=string.Join("\n",lines.Where(l=>l!=null)),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,Padding=new Thickness(12)}};
 dialog.ShowDialog();
 };
 wrap.Children.Add(card);}
 band.Children.Add(wrap);board.Children.Add(band);}
 tabs.Items.Add(Tab("ランク表示",new ScrollViewer{Content=board,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));tabs.Items.Add(Tab("評価詳細",MakeGrid(data)));
 note.Children.Add(Text("提示信頼度：100回以上＝高、30回以上＝中、10回以上＝低、それ未満＝参考。カード取得の因果効果ではありません。"));
 note.Children.Add(Text("暫定スコア＝50＋0.8×(選択率－50)＋0.8×勝率差×補正係数。補正係数＝取得・未取得の少ない方のラン数÷10（最大1）。比較不可なら勝率差0。S:80以上、A:65以上、B:45以上、C:30以上。"));
 return panel;
 }
 void Results(bool tierMode=false){
 Localization.Clear();
 var header=Page(tierMode?"カード評価・Tier表":"結果確認");var p=new StackPanel{Margin=new Thickness(12)};var ch=Characters();Field(p,"キャラクター",ch);var modelFilter=new ComboBox{Margin=new Thickness(0,4,0,8)};Field(p,"モデル（計測時の世代）",modelFilter);var batch=new ComboBox{Margin=new Thickness(0,4,0,8)};Field(p,"計測結果（日時・難易度・ラン数）",batch);var asc=Choice(new[]{"全アセンション"}.Concat(Enumerable.Range(0,11).Select(i=>"A"+i)));Field(p,"アセンション",asc);var experimentFilter=Choice(new[]{"通常計測","実験計測","すべて"});Field(p,"計測方式",experimentFilter);var chapter=Choice(new[]{"全章","1章","2章","3章"});var only=new CheckBox{Content="雛森専用カードのみ表示"};if(tierMode){Field(p,"提示・取得した章",chapter);p.Children.Add(only);}var status=Text("");p.Children.Add(status);var tabs=new TabControl();var conditions=Tab("表示条件",new ScrollViewer{Content=p,VerticalScrollBarVisibility=ScrollBarVisibility.Auto});root.Children.Add(tabs);tabs.Items.Add(conditions);JsonElement[] batches=Array.Empty<JsonElement>();bool loading=false;
 JsonElement[] filtered=Array.Empty<JsonElement>();string[] modelKeys=Array.Empty<string>();
 string ModelKey(JsonElement b){
 var path=Str(b,"model");var hash=Str(b,"model_sha256");
 var versions=Arr(Get(b,"rows")).Select(r=>Str(r,"version")).Distinct().OrderBy(v=>v).ToArray();
 return path+"|"+string.Join(",",versions)+"|"+(hash=="不明"?"":hash);
 }
 string ModelLabel(JsonElement b){
 var path=Str(b,"model");var parts=path.Split('/');
 var name=parts.Length>=2&&parts[^1]=="latest.pt"?parts[^2]:parts.Length>=3&&parts[^2]=="checkpoints"?parts[^3]:parts[^1];
 if(string.IsNullOrWhiteSpace(name)||name=="不明")name="モデル情報なし／ランダム";
 var versions=Arr(Get(b,"rows")).Select(r=>Str(r,"version")).Distinct().ToArray();
 var hash=Str(b,"model_sha256");
 return name+" / 世代 "+string.Join(",",versions)+(hash.Length>=8?" / "+hash[..8]:"");
 }
 bool HasHinaV4A10(JsonElement b)=>Str(b,"model").Split('/').Any(part=>string.Equals(part,"hinamori-training-v4-A10",StringComparison.OrdinalIgnoreCase));
 bool Pooled()=>tierMode&&ids[ch.SelectedIndex]=="HINAMORI"&&modelFilter.SelectedIndex==1;
 void FilterBatches(){
 loading=true;
 try{
 var index=modelFilter.SelectedIndex-(tierMode&&ids[ch.SelectedIndex]=="HINAMORI"?2:1);
 asc.IsEnabled=!Pooled();batch.IsEnabled=!Pooled();
 if(Pooled())asc.SelectedIndex=11;
 filtered=Pooled()?batches.Where(b=>HasHinaV4A10(b)&&Arr(Get(b,"rows")).Any(r=>Str(r,"asc")=="10")).ToArray():index>=0&&index<modelKeys.Length?batches.Where(b=>ModelKey(b)==modelKeys[index]).ToArray():batches;
 filtered=filtered.Where(b=>experimentFilter.SelectedIndex==2||(Arr(Get(Get(b,"priority"),"cards")).Any()==(experimentFilter.SelectedIndex==1))).ToArray();
 batch.ItemsSource=new[]{$"すべての計測結果（{filtered.Sum(b=>Arr(Get(b,"rows")).Count(r=>!Pooled()||Str(r,"asc")=="10"))}ラン）"}.Concat(filtered.Select(b=>(Arr(Get(Get(b,"priority"),"cards")).Any()?"【実験】":"")+BatchLabel(b))).ToArray();
 batch.SelectedIndex=0;
 }finally{loading=false;}
 }
 void Render(){if(loading)return;var selected=batch.SelectedIndex;var rows=(selected>0?filtered.Skip(selected-1).Take(1):filtered).SelectMany(b=>Arr(Get(b,"rows"))).Where(r=>asc.SelectedIndex<=0||Str(r,"asc")== (asc.SelectedIndex-1).ToString()).ToArray();var previous=(tabs.SelectedItem as TabItem)?.Header?.ToString();while(tabs.Items.Count>1)tabs.Items.RemoveAt(1);if(tierMode){tabs.Items.Add(Tab("Tier表",TierView(rows,chapter.SelectedIndex,only.IsChecked==true,Pooled())));tabs.SelectedIndex=1;return;}tabs.Items.Add(Tab("全体結果",Stats(rows)));var list=new DataGrid{AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,ItemsSource=rows.Select((r,i)=>new RunEntry(i+1,Str(r,"seed"),Str(r,"asc"),Win(r)?"勝利":Get(r,"win").ValueKind==JsonValueKind.False?"敗北":"不明",Str(r,"pos"),Str(r,"version"))).ToArray()};var individual=new TabControl();
 var d=new DockPanel();var detail=new ContentControl();
 var detailTab=Tab("ラン詳細",detail);detailTab.IsEnabled=false;
 void OpenRun(){
 if(list.SelectedItem is not RunEntry e)return;
 var r=rows[e.No-1];var dt=Stats(new[]{r});
 dt.Items.Add(Tab("元データ",new TextBox{Text=JsonSerializer.Serialize(r,new JsonSerializerOptions{WriteIndented=true}),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));
 var panel=new DockPanel();var info=Text($"ラン {e.No} / シード {e.Seed} / A{e.Asc} / {e.結果} / 世代 {e.Model}");
 DockPanel.SetDock(info,Dock.Top);panel.Children.Add(info);
 var back=Btn("ラン一覧へ戻る",()=>individual.SelectedIndex=0);DockPanel.SetDock(back,Dock.Top);panel.Children.Add(back);panel.Children.Add(dt);
 detail.Content=panel;detailTab.IsEnabled=true;individual.SelectedItem=detailTab;
 }
 var open=Btn("選択したランの詳細",OpenRun);open.IsEnabled=false;
 list.SelectionChanged+=(_,_)=>open.IsEnabled=list.SelectedItem is RunEntry;
 list.MouseDoubleClick+=(_,_)=>OpenRun();
 DockPanel.SetDock(open,Dock.Top);d.Children.Add(open);d.Children.Add(list);
 individual.Items.Add(Tab("ラン一覧",d));individual.Items.Add(detailTab);
 tabs.Items.Add(Tab("個別結果",individual));if(ids[ch.SelectedIndex]!="HINAMORI"&&(modelFilter.SelectedIndex<=0||selected>0))tabs.Items.Add(Tab("AI評価",AiPage(ids[ch.SelectedIndex],selected>0&&selected<=filtered.Length?Str(filtered[selected-1],"id"):"",asc.SelectedIndex-1)));var target=tabs.Items.OfType<TabItem>().FirstOrDefault(t=>t.Header?.ToString()==previous);tabs.SelectedItem=target??conditions;}
 void ExportReport(){
 if(busy||loading)return;
 try{
 var selected=batch.SelectedIndex;
 var groups=(selected>0?filtered.Skip(selected-1).Take(1):filtered).Select(b=>new{
 計測ID=Str(b,"id"),日時=Str(b,"created"),モデル=ModelLabel(b),モデルハッシュ=Str(b,"model_sha256"),優先取得条件=Get(b,"priority").ValueKind==JsonValueKind.Object?Get(b,"priority"):(JsonElement?)null,
 ラン=Arr(Get(b,"rows")).Where(r=>asc.SelectedIndex<=0||Str(r,"asc")== (asc.SelectedIndex-1).ToString()).ToArray()
 }).Where(b=>b.ラン.Length>0).ToArray();
 var runs=groups.SelectMany(b=>b.ラン).ToArray();
 if(runs.Length==0){MessageBox.Show("出力対象の計測結果がありません。");return;}
 var dialog=new Microsoft.Win32.SaveFileDialog{Title="ChatGPT分析用レポートを保存",Filter="JSONレポート (*.json)|*.json",FileName=$"AIDefect-report-{ids[ch.SelectedIndex]}-{DateTime.Now:yyyyMMdd-HHmmss}.json",AddExtension=true,DefaultExt=".json"};
 if(dialog.ShowDialog()!=true)return;
 var characterName=names[ch.SelectedIndex];var modelCondition=modelFilter.Text;var batchCondition=batch.Text;var ascCondition=asc.Text;var chapterCondition=tierMode?chapter.Text:"全章";var onlyCondition=tierMode&&only.IsChecked==true;
 var stage=Text("準備中",16);var detail=Text("0 / "+runs.Length+" ラン");var bar=new ProgressBar{Minimum=0,Maximum=100,Height=22,Margin=new Thickness(0,12,0,8)};
 var elapsed=Text("経過時間：00:00:00");var clock=Stopwatch.StartNew();
 var timer=new System.Windows.Threading.DispatcherTimer{Interval=TimeSpan.FromSeconds(1)};
 timer.Tick+=(_,_)=>elapsed.Text="経過時間："+clock.Elapsed.ToString(@"hh\:mm\:ss");
 var panel=new StackPanel{Margin=new Thickness(24)};panel.Children.Add(stage);panel.Children.Add(bar);panel.Children.Add(detail);panel.Children.Add(elapsed);
 var progressWindow=new Window{Title="分析レポート出力中",Owner=this,Width=480,SizeToContent=SizeToContent.Height,ResizeMode=ResizeMode.NoResize,WindowStartupLocation=WindowStartupLocation.CenterOwner,Content=panel};
 bool finished=false;Exception? failure=null;
 progressWindow.Closing+=(_,e)=>{if(!finished)e.Cancel=true;};
 var progress=new Progress<(string stage,int done,int total,bool indeterminate)>(v=>{
 if(finished)return;stage.Text=v.stage;bar.IsIndeterminate=v.indeterminate;
 if(!v.indeterminate){bar.Value=v.total==0?100:100.0*v.done/v.total;detail.Text=$"{v.done:N0} / {v.total:N0} 件（{bar.Value:F1}%）";}
 else detail.Text="処理中…（件数で計測できない工程）";
 });
 IProgress<(string stage,int done,int total,bool indeterminate)> reporter=progress;
 busy=true;
 progressWindow.Loaded+=async (_,_)=>{
 timer.Start();
 try{await Task.Run(()=>{
 var cardIds=new HashSet<string>();var relicIds=new HashSet<string>();var enemyIds=new HashSet<string>();
 void AddKeys(JsonElement r,string field,HashSet<string> set){var v=Get(r,field);if(v.ValueKind==JsonValueKind.Object)foreach(var p in v.EnumerateObject())set.Add(p.Name);}
 int processed=0;reporter.Report(("ランデータを集計中",0,runs.Length,false));
 foreach(var r in runs){
 AddKeys(r,"cards",cardIds);AddKeys(r,"final_cards",cardIds);AddKeys(r,"card_uses",cardIds);AddKeys(r,"relic",relicIds);AddKeys(r,"final_relics",relicIds);
 void AddInventory(JsonElement inv){foreach(var k in new[]{"deck","relics"})foreach(var v in Arr(Get(inv,k))){var id=v.ValueKind==JsonValueKind.String?v.GetString():Str(v,"id");if(!string.IsNullOrEmpty(id))(k=="deck"?cardIds:relicIds).Add(id);}}
 foreach(var c in Arr(Get(r,"combats"))){enemyIds.Add(Str(c,"encounter"));AddInventory(c);AddInventory(Get(c,"pre_route_inventory"));AddKeys(c,"card_decisions",cardIds);foreach(var v in Arr(Get(c,"deck_ids")))if(v.ValueKind==JsonValueKind.String)cardIds.Add(v.GetString()!);foreach(var v in Arr(Get(c,"relic_ids")))if(v.ValueKind==JsonValueKind.String)relicIds.Add(v.GetString()!);}
 foreach(var k in new[]{"boss1","boss2","boss3"}){var snap=Str(Get(r,k),"snap");if(!string.IsNullOrEmpty(snap)){try{using var doc=JsonDocument.Parse(snap);AddInventory(doc.RootElement);}catch(JsonException){}}}
 foreach(var q in Arr(Get(r,"reward_decisions")))foreach(var v in Arr(Get(q,"options"))){var id=Str(v,"card");if(!string.IsNullOrEmpty(id)&&id!="null")cardIds.Add(id);}
 processed++;if(processed%10==0||processed==runs.Length)reporter.Report(("ランデータを集計中",processed,runs.Length,false));
 }
 reporter.Report(("日本語辞書と集計情報を作成中",0,0,true));
 string Normalize(string id,string prefix)=>id.StartsWith(prefix)?id[prefix.Length..]:id;
 var report=new{
 形式="AIDefect分析レポート v2",追加記録ラン数=runs.Count(x=>Str(x,"analysis_schema")=="2"),追加記録説明="hand_decisionsとplayable_decisionsは判断フレーム数（ドロー回数ではない）。selected_playsはAIの明示的使用のみ。pre_route_inventoryは直前のルート選択時の状態。observed_power_maxは観測最大値であり獲得・消費総量ではない。旧記録の欠損はゼロと扱わない。",出力日時=DateTimeOffset.Now,キャラクター=characterName,モデル条件=modelCondition,計測条件=batchCondition,アセンション条件=ascCondition,章条件=chapterCondition,雛森専用カード表示=onlyCondition,
 概要=new{ラン数=runs.Length,勝利=runs.Count(Win),敗北=runs.Count(x=>Get(x,"win").ValueKind==JsonValueKind.False&&Get(x,"stuck").ValueKind!=JsonValueKind.True),異常終了=runs.Count(x=>Get(x,"stuck").ValueKind==JsonValueKind.True),戦闘記録あり=runs.Count(x=>Arr(Get(x,"combats")).Any()),カード報酬記録あり=runs.Count(x=>Get(x,"cards").ValueKind==JsonValueKind.Object)},
 カード辞書=cardIds.OrderBy(x=>x).ToDictionary(x=>x,x=>new{名称=Localized("cards",Normalize(x,"CARD."),"title"),効果=Localized("cards",Normalize(x,"CARD."),"description")}),
 レリック辞書=relicIds.OrderBy(x=>x).ToDictionary(x=>x,x=>new{名称=Localized("relic",Normalize(x,"RELIC."),"title"),効果=Localized("relic",Normalize(x,"RELIC."),"description")}),
 敵辞書=enemyIds.OrderBy(x=>x).ToDictionary(x=>x,x=>Localized("encounters",x,"title")),
 注意="ランの元データを保存。章・専用カードの条件はTier表示条件として記録し、元データは削除しません。戦闘開始時の記録のみの場合、使用履歴や個別所持IDは推定できません。同一シードの再計測を含みます。",
 計測結果=groups
 };
 reporter.Report(("JSONファイルを保存中",0,0,true));
 var temporary=dialog.FileName+"."+Guid.NewGuid().ToString("N")+".tmp";
 try{
 using(var stream=System.IO.File.Create(temporary))JsonSerializer.Serialize(stream,report,new JsonSerializerOptions{Encoder=System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,WriteIndented=false});
 System.IO.File.Move(temporary,dialog.FileName,true);
 }finally{if(System.IO.File.Exists(temporary))System.IO.File.Delete(temporary);}
 });}catch(Exception ex){failure=ex;}finally{timer.Stop();finished=true;progressWindow.Close();}
 };
 try{progressWindow.ShowDialog();}finally{busy=false;}
 if(failure!=null)throw failure;
 MessageBox.Show($"分析レポートを保存しました。\n{runs.Length:N0}ラン\n所要時間：{clock.Elapsed.ToString(@"hh\:mm\:ss")}\n{dialog.FileName}\nChatGPTにこのファイルを添付してください。");
 }catch(Exception ex){MessageBox.Show("レポート出力に失敗しました："+ex.Message);}
 }
 async Task Load(){if(busy)return;busy=true;loading=true;ch.IsEnabled=false;status.Text="読み込み中";try{using var proc=Process.Start(Command("report",ids[ch.SelectedIndex]))!;var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();var output=await stdout;var error=await stderr;if(proc.ExitCode!=0)throw new Exception(error);var line=output.Split('\n').LastOrDefault(x=>x.StartsWith("REPORT_JSON:"))??throw new Exception("結果データなし");using var doc=JsonDocument.Parse(line["REPORT_JSON:".Length..]);batches=Arr(doc.RootElement.Clone()).ToArray();var groups=batches.GroupBy(ModelKey).ToArray();modelKeys=groups.Select(g=>g.Key).ToArray();modelFilter.ItemsSource=(tierMode&&ids[ch.SelectedIndex]=="HINAMORI"?new[]{"すべてのモデル","hinamori-training-v4-A10 / 全世代"}:new[]{"すべてのモデル"}).Concat(groups.Select(g=>ModelLabel(g.First())+$"（{g.Sum(b=>Arr(Get(b,"rows")).Count())}ラン）")).ToArray();modelFilter.SelectedIndex=tierMode&&groups.Length>0?(ids[ch.SelectedIndex]=="HINAMORI"?2:1):0;FilterBatches();status.Text=batches.Length==0?"計測データなし":"読み込み完了";}catch(Exception ex){batches=Array.Empty<JsonElement>();filtered=Array.Empty<JsonElement>();modelKeys=Array.Empty<string>();modelFilter.ItemsSource=null;batch.ItemsSource=null;status.Text=ex.Message;}finally{busy=false;loading=false;ch.IsEnabled=true;Render();}}
 experimentFilter.SelectionChanged+=(_,_)=>{if(!loading){FilterBatches();Render();}};
 modelFilter.SelectionChanged+=(_,_)=>{if(!loading){FilterBatches();Render();}};batch.SelectionChanged+=(_,_)=>Render();asc.SelectionChanged+=(_,_)=>Render();chapter.SelectionChanged+=(_,_)=>Render();only.Checked+=(_,_)=>Render();only.Unchecked+=(_,_)=>Render();ch.SelectionChanged+=async (_,_)=>await Load();p.Children.Add(Btn("更新",async ()=>await Load()));p.Children.Add(Btn("分析レポート出力（ChatGPT用）",ExportReport));p.Children.Add(Btn(tierMode?"Tier表を表示":"全体結果を表示",()=>{if(!busy&&tabs.Items.Count>1)tabs.SelectedIndex=1;}));tabs.SelectedIndex=0;_=Load();
 }
 public record RunEntry(int No,string Seed,string Asc,string 結果,string 到達情報,string Model);
}
