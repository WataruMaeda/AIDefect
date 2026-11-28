using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace AIDefect.Manager;
public static class Program {
 [STAThread] public static void Main() => new Application().Run(new ManagerWindow());
}
public sealed class ManagerWindow : Window {
 readonly ComboBox character = new(), asc = new(), device = new();
 readonly TextBox runs = new(){Text="100"}, model = new(), log = new(){IsReadOnly=true, AcceptsReturn=true, VerticalScrollBarVisibility=ScrollBarVisibility.Auto, TextWrapping=TextWrapping.Wrap};
 readonly Button start = new(){Content="ラン開始"}, history = new(){Content="結果一覧"};
 readonly TextBlock status = new(){Text="待機中"};
 bool busy;
 public ManagerWindow(){
 Title="AIDefect Manager"; Width=850; Height=720; MinWidth=550; MinHeight=500;
 var panel=new DockPanel{Margin=new Thickness(20)}; Content=panel;
 var settings=new StackPanel(); DockPanel.SetDock(settings,Dock.Top); panel.Children.Add(settings);
 settings.Children.Add(new TextBlock{Text="AIDefect Manager",FontSize=26,Margin=new Thickness(0,0,0,12)});
 foreach(var c in new[]{"IRONCLAD","SILENT","REGENT","NECROBINDER","DEFECT","HINAMORI"}) character.Items.Add(c);
 character.SelectedIndex=0; for(int i=0;i<=10;i++)asc.Items.Add(i); asc.SelectedIndex=10;
 device.Items.Add("cpu");device.Items.Add("cuda");device.SelectedIndex=0;
 void Field(string name,Control control){settings.Children.Add(new TextBlock{Text=name,Margin=new Thickness(0,8,0,3)});settings.Children.Add(control);}
 Field("キャラクター",character); Field("アセンション",asc);Field("ラン回数",runs);Field("デバイス",device);
 Field("モデルのWSLパス（空欄なら既定モデル）",model);
 settings.Children.Add(new TextBlock{Text="雛森はエンジン対応前のため実行不可。モデルは信頼できるものだけ使用してください。",TextWrapping=TextWrapping.Wrap});
 var buttons=new StackPanel{Orientation=Orientation.Horizontal,Margin=new Thickness(0,12,0,8)};
 foreach(var b in new[]{start,history}){b.Padding=new Thickness(16,6,16,6);b.Margin=new Thickness(0,0,8,0);buttons.Children.Add(b);}
 settings.Children.Add(buttons);settings.Children.Add(status);panel.Children.Add(log);
 start.Click+=async (_,_)=>{if(!int.TryParse(runs.Text,out int n)||n<1||n>100000){MessageBox.Show("ラン回数は1〜100000");return;} await Execute("run",character.Text,asc.Text,n.ToString(),device.Text,model.Text);};
 history.Click+=async (_,_)=>await Execute("history",character.Text);
 Closing+=(_,e)=>{if(busy){e.Cancel=true;MessageBox.Show("実行終了後に閉じてください。");}};
 }
 async Task Execute(params string[] args){
 if(busy)return;busy=true;start.IsEnabled=history.IsEnabled=false;log.Clear();status.Text="実行中";
 try{
 var psi=new ProcessStartInfo("wsl.exe"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true,StandardOutputEncoding=System.Text.Encoding.UTF8,StandardErrorEncoding=System.Text.Encoding.UTF8};
 foreach(var a in new[]{"-d","Ubuntu-24.04","--cd","~","--exec","python3.12","AIDefect/manager.py"}.Concat(args))psi.ArgumentList.Add(a);
 using var p=new Process{StartInfo=psi};
 void Append(string? s){if(s!=null)Dispatcher.BeginInvoke(new Action(()=>{log.AppendText(s+Environment.NewLine);log.ScrollToEnd();}));}
 p.OutputDataReceived+=(_,e)=>Append(e.Data);p.ErrorDataReceived+=(_,e)=>Append(e.Data);
 p.Start();p.BeginOutputReadLine();p.BeginErrorReadLine();await p.WaitForExitAsync();status.Text=p.ExitCode==0?"完了":$"エラー ({p.ExitCode})";
 }catch(Exception e){status.Text="起動失敗";log.AppendText(e.Message);}finally{busy=false;start.IsEnabled=history.IsEnabled=true;}
 }
}
