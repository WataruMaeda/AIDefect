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
 void Home(){var p=Page("AIDefect Manager",false);p.Children.Add(Btn("計測 — 自動ラン",Measure));p.Children.Add(Btn("結果確認 — 全体・個別",Results));}
 ProcessStartInfo Command(params string[] args){var psi=new ProcessStartInfo("wsl.exe"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};foreach(var a in new[]{"-d","Ubuntu-24.04","--cd","~","--exec","python3.12","AIDefect/manager.py"}.Concat(args))psi.ArgumentList.Add(a);return psi;}
 void Measure(){
 var p=Page("計測条件設定");var ch=Characters();var asc=Choice(Enumerable.Range(0,11).Select(i=>i.ToString()),10);var device=Choice(new[]{"cpu","cuda"});var runs=new TextBox{Text="100"};var model=new TextBox();
 Field(p,"キャラクター",ch);Field(p,"アセンション",asc);Field(p,"ラン回数",runs);Field(p,"デバイス",device);Field(p,"信頼できるモデルのWSLパス（空欄で既定）",model);
 p.Children.Add(Text("雛森はエンジン未対応。既定モデルはアイアンクラッドとネクロバインダー。"));
 var status=Text("待機中");var log=new TextBox{IsReadOnly=true,AcceptsReturn=true,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,TextWrapping=TextWrapping.Wrap};Button? start=null;
 start=Btn("計測開始",async ()=>{if(busy)return;if(!int.TryParse(runs.Text,out var n)||n<1||n>100000){MessageBox.Show("ラン回数は1〜100000");return;}busy=true;start!.IsEnabled=false;log.Clear();status.Text="計測中";
 try{using var proc=new Process{StartInfo=Command("run",ids[ch.SelectedIndex],asc.Text,n.ToString(),device.Text,model.Text)};void Append(string? s){if(s!=null)Dispatcher.BeginInvoke(new Action(()=>{log.AppendText(s+Environment.NewLine);log.ScrollToEnd();}));}proc.OutputDataReceived+=(_,e)=>Append(e.Data);proc.ErrorDataReceived+=(_,e)=>Append(e.Data);proc.Start();proc.BeginOutputReadLine();proc.BeginErrorReadLine();await proc.WaitForExitAsync();status.Text=proc.ExitCode==0?"完了":"エラー "+proc.ExitCode;}catch(Exception ex){status.Text=ex.Message;}finally{busy=false;start.IsEnabled=true;}});
 p.Children.Add(start);p.Children.Add(status);p.Children.Add(Btn("結果確認へ",()=>{if(!busy)Results();}));root.Children.Add(log);
 }
 static JsonElement Get(JsonElement e,string key)=>e.ValueKind==JsonValueKind.Object&&e.TryGetProperty(key,out var v)?v:default;
 static string Str(JsonElement e,string key){var v=Get(e,key);return v.ValueKind==JsonValueKind.Undefined?"不明":v.ToString();}
 static bool Win(JsonElement e)=>Get(e,"win").ValueKind==JsonValueKind.True;
 static IEnumerable<JsonElement> Arr(JsonElement e)=>e.ValueKind==JsonValueKind.Array?e.EnumerateArray().ToArray():Array.Empty<JsonElement>();
 static DataGrid MakeGrid(object rows)=>new(){ItemsSource=(System.Collections.IEnumerable)rows,AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,CanUserDeleteRows=false};
 static TabItem Tab(string name,object content)=>new(){Header=name,Content=content};
 static DataGrid Items(IEnumerable<JsonElement> rows,string field){
 var stats=new Dictionary<string,int[]>();foreach(var r in rows){var obj=Get(r,field);if(obj.ValueKind!=JsonValueKind.Object)continue;foreach(var item in obj.EnumerateObject()){if(item.Name.StartsWith("_"))continue;var v=Arr(item.Value).ToArray();if(v.Length!=6||v.Any(x=>x.ValueKind!=JsonValueKind.Number))continue;int offered=v.Take(3).Sum(x=>x.GetInt32()),picked=v.Skip(3).Sum(x=>x.GetInt32());if(!stats.TryGetValue(item.Name,out var s))stats[item.Name]=s=new int[4];s[0]+=offered;s[1]+=picked;if(picked>0){s[2]++;if(Win(r))s[3]++;}}}
 if(field=="relic")return MakeGrid(stats.OrderByDescending(x=>x.Value[0]).Select(x=>new{ID=x.Key,出現=x.Value[0],明示スキップ=x.Value[1]}).ToArray());
 return MakeGrid(stats.OrderByDescending(x=>x.Value[1]).Select(x=>new{ID=x.Key,提示=x.Value[0],選択=x.Value[1],選択率=x.Value[0]>0?((double)x.Value[1]/x.Value[0]).ToString("P1"):"-",選択ラン勝率=x.Value[2]>0?((double)x.Value[3]/x.Value[2]).ToString("P1"):"-",選択ラン数=x.Value[2]}).ToArray());
 }
 static TabControl Stats(JsonElement[] rows){var t=new TabControl();int wins=rows.Count(Win),loss=rows.Count(x=>Get(x,"win").ValueKind==JsonValueKind.False);t.Items.Add(Tab("基本統計",Text($"ラン数: {rows.Length}   勝利: {wins}   敗北: {loss}   不明: {rows.Length-wins-loss}   勝率: {(wins+loss>0?((double)wins/(wins+loss)).ToString("P1"):"-")}",20)));t.Items.Add(Tab("カード報酬",Items(rows,"cards")));t.Items.Add(Tab("古代人の選択",Items(rows,"ancient")));t.Items.Add(Tab("レリック報酬（取得数ではない）",Items(rows,"relic")));return t;}
 void Results(){
 var p=Page("結果確認");var ch=Characters();Field(p,"キャラクター",ch);var batch=new ComboBox{Margin=new Thickness(0,4,0,8)};Field(p,"計測単位（異なるモデル等を混ぜない場合は個別指定）",batch);var asc=Choice(new[]{"全アセンション"}.Concat(Enumerable.Range(0,11).Select(i=>"A"+i)));Field(p,"アセンション",asc);var status=Text("");p.Children.Add(status);var tabs=new TabControl();root.Children.Add(tabs);JsonElement[] batches=Array.Empty<JsonElement>();bool loading=false;
 void Render(){if(loading)return;var selected=batch.SelectedIndex;var rows=(selected>0?batches.Skip(selected-1).Take(1):batches).SelectMany(b=>Arr(Get(b,"rows"))).Where(r=>asc.SelectedIndex<=0||Str(r,"asc")== (asc.SelectedIndex-1).ToString()).ToArray();tabs.Items.Clear();tabs.Items.Add(Tab("全体結果",Stats(rows)));var list=new DataGrid{AutoGenerateColumns=true,IsReadOnly=true,CanUserAddRows=false,ItemsSource=rows.Select((r,i)=>new RunEntry(i+1,Str(r,"seed"),Str(r,"asc"),Win(r)?"勝利":Get(r,"win").ValueKind==JsonValueKind.False?"敗北":"不明",Str(r,"pos"),Str(r,"version"))).ToArray()};var d=new DockPanel();var detail=new ContentControl();var open=Btn("選択したランの詳細",()=>{if(list.SelectedItem is RunEntry e){var r=rows[e.No-1];var dt=Stats(new[]{r});dt.Items.Add(Tab("元データ",new TextBox{Text=JsonSerializer.Serialize(r,new JsonSerializerOptions{WriteIndented=true}),IsReadOnly=true,TextWrapping=TextWrapping.Wrap,VerticalScrollBarVisibility=ScrollBarVisibility.Auto}));detail.Content=dt;}});DockPanel.SetDock(open,Dock.Top);d.Children.Add(open);var split=new Grid();split.RowDefinitions.Add(new RowDefinition());split.RowDefinitions.Add(new RowDefinition());split.Children.Add(list);System.Windows.Controls.Grid.SetRow(detail,1);split.Children.Add(detail);d.Children.Add(split);tabs.Items.Add(Tab("個別結果",d));}
 async Task Load(){if(busy)return;busy=true;loading=true;ch.IsEnabled=false;status.Text="読み込み中";try{using var proc=Process.Start(Command("report",ids[ch.SelectedIndex]))!;var stdout=proc.StandardOutput.ReadToEndAsync();var stderr=proc.StandardError.ReadToEndAsync();await proc.WaitForExitAsync();var output=await stdout;var error=await stderr;if(proc.ExitCode!=0)throw new Exception(error);var line=output.Split('\n').LastOrDefault(x=>x.StartsWith("REPORT_JSON:"))??throw new Exception("結果データなし");using var doc=JsonDocument.Parse(line["REPORT_JSON:".Length..]);batches=Arr(doc.RootElement.Clone()).ToArray();batch.ItemsSource=new[]{"全計測（混合集計）"}.Concat(batches.Select(b=>$"{Str(b,"created")} / A{Str(b,"asc")} / {Str(b,"model")} / {Str(b,"status")}")).ToArray();batch.SelectedIndex=0;status.Text=batches.Length==0?"計測データなし":"読み込み完了";}catch(Exception ex){batches=Array.Empty<JsonElement>();batch.ItemsSource=null;status.Text=ex.Message;}finally{busy=false;loading=false;ch.IsEnabled=true;Render();}}
 batch.SelectionChanged+=(_,_)=>Render();asc.SelectionChanged+=(_,_)=>Render();ch.SelectionChanged+=async (_,_)=>await Load();p.Children.Add(Btn("更新",async ()=>await Load()));_=Load();
 }
 public record RunEntry(int No,string Seed,string Asc,string 結果,string 到達情報,string Model);
}
