using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Forms;

public partial class MainForm
{
    static readonly string[] FeedbackFields={"id","created","edition","version","area","kind","message","contact"};
    static readonly string[] FeedbackTitles={"编号","时间 (UTC)","版别","版本","功能","分类","反馈内容","联系方式"};

    internal static string FormatFeedback(IEnumerable<string[]> rows,bool csv,bool contacts)
    {
        int count=contacts?8:7;
        var output=new StringBuilder(csv?String.Join(",",FeedbackTitles.Take(count))+"\r\n":"[");
        foreach (var row in rows)
        {
            if (!csv) output.Append(output.Length==1?"\n  {":",\n  {");
            for (int i=0;i<count;i++)
            {
                if (i>0) output.Append(',');
                string value=row[i];
                if (csv)
                {
                    string trimmed=value.TrimStart();
                    if (trimmed.Length>0 && "=+-@＝＋－＠".IndexOf(trimmed[0])>=0) value="'"+value;
                    output.Append('"').Append(value.Replace("\"","\"\"")).Append('"');
                }
                else output.Append('"').Append(FeedbackFields[i]).Append("\":\"").Append(MiniJson.JsonEsc(value)).Append('"');
            }
            output.Append(csv?"\r\n":"}");
        }
        return csv?output.ToString():output.Append("\n]").ToString();
    }

    void ShowFeedbackInbox(string endpoint,string key)
    {
        using (var dialog=AddonWindow("玩家反馈中心",820,528))
        {
            var search=new TextBox { Left=68,Top=18,Width=318,AccessibleName="搜索版别、版本、功能或正文" };
            var refresh=new Button { Text="刷新",Left=396,Top=14,Width=80,Height=32 };
            var contacts=new ThemedCheckBox { Text="导出含联系方式",Left=488,Top=16,Width=146,Height=28,Visible=false };
            var export=new Button { Text="导出当前结果…",Left=642,Top=14,Width=162,Height=32,Enabled=false };
            var list=new BufferedListView { Left=16,Top=60,Width=788,Height=260,View=View.Details,FullRowSelect=true,MultiSelect=false,HideSelection=false,HeaderStyle=ColumnHeaderStyle.Nonclickable };
            int[] widths={54,156,65,65,100,86,236};
            for (int i=0;i<widths.Length;i++) list.Columns.Add(FeedbackTitles[i],widths[i]);
            var detail=new TextBox { Left=16,Top=332,Width=788,Height=132,Multiline=true,ReadOnly=true,ScrollBars=ScrollBars.Vertical };
            var status=new Label { Left=16,Top=482,Width=670,Height=36 };
            var close=new Button { Text="关闭",Left=708,Top=480,Width=96,Height=32,DialogResult=DialogResult.Cancel };
            dialog.CancelButton=close;
            dialog.Controls.AddRange(new Control[]{new Label { Left=16,Top=20,Width=50,Text="搜索" },search,refresh,contacts,export,list,detail,status,close});
            var rows=new List<string[]>();
            bool admin=false;
            Action render=delegate {
                var words=search.Text.Split(new[]{' '},StringSplitOptions.RemoveEmptyEntries);
                list.BeginUpdate();
                try
                {
                    list.Items.Clear(); detail.Clear();
                    foreach (var row in rows)
                    {
                        string text=String.Join(" ",row);
                        if (!words.All(w=>text.IndexOf(w,StringComparison.OrdinalIgnoreCase)>=0)) continue;
                        var cells=row.Take(7).ToArray(); cells[6]=cells[6].Replace('\r',' ').Replace('\n',' ');
                        list.Items.Add(new ListViewItem(cells) { Tag=row });
                    }
                }
                finally { list.EndUpdate(); }
                export.Enabled=list.Items.Count>0;
                status.Text="显示 "+list.Items.Count+" / "+rows.Count+" 条 · "+(admin?"管理员":"协作者 · 不含联系方式")+" · 可用空格组合搜索";
                if (list.Items.Count>0) list.Items[0].Selected=true;
            };
            list.SelectedIndexChanged+=delegate {
                if (list.SelectedItems.Count==0) { detail.Clear(); return; }
                var row=(string[])list.SelectedItems[0].Tag;
                detail.Text=row[6].Replace("\r\n","\n").Replace("\n","\r\n")+(admin?"\r\n\r\n联系方式："+(row[7]==""?"未填写":row[7]):"");
            };
            search.TextChanged+=delegate { render(); };
            export.Click+=delegate {
                using (var save=new SaveFileDialog { FileName="RX玩家反馈",Filter="Excel 可读 CSV|*.csv|JSON 数据|*.json",AddExtension=true })
                {
                    if (save.ShowDialog(dialog)!=DialogResult.OK) return;
                    bool csv=save.FilterIndex==1;
                    try
                    {
                        var data=list.Items.Cast<ListViewItem>().Select(item=>(string[])item.Tag);
                        File.WriteAllText(save.FileName,FormatFeedback(data,csv,admin && contacts.Checked),new UTF8Encoding(csv));
                        status.Text="已导出 "+list.Items.Count+" 条反馈。";
                    }
                    catch (Exception ex) { MessageBox.Show(dialog,ex.Message,"导出失败"); }
                }
            };
            var stop=new CancellationTokenSource();
            dialog.FormClosed+=delegate { stop.Cancel(); };
            Action load=delegate {
                refresh.Enabled=search.Enabled=export.Enabled=false;
                contacts.Visible=contacts.Checked=false;
                rows.Clear(); list.Items.Clear(); detail.Clear(); status.Text="正在读取玩家反馈…";
                ThreadPool.QueueUserWorkItem(delegate {
                    var result=new List<string[]>();
                    string error=null;
                    bool allowed=true;
                    try
                    {
                        long cursor=long.MaxValue;
                        while (!stop.IsCancellationRequested)
                        {
                            string path="/feedback"+(result.Count==0?"":"?before="+cursor);
                            var page=MiniJson.Parse(HubCall(endpoint,key,path,"GET",null)) as Dictionary<string,object>;
                            if (page==null || !true.Equals(page["ok"])) throw new FormatException();
                            allowed=allowed && true.Equals(page["contacts"]);
                            var items=(List<object>)page["items"];
                            foreach (var value in items)
                            {
                                var item=(Dictionary<string,object>)value;
                                long id=MiniJson.JsonDictLong(item,"id",0);
                                if (id<=0 || id>=cursor) throw new FormatException();
                                cursor=id;
                                result.Add(FeedbackFields.Select(field=>MiniJson.JsonDictStr(item,field)).ToArray());
                            }
                            if (!(bool)page["more"]) break;
                            if (items.Count==0) throw new FormatException();
                        }
                        if (!allowed) foreach (var row in result) row[7]="";
                    }
                    catch (Exception ex) { error=HubErrorText(ex); }
                    SafeBeginInvoke(delegate {
                        if (dialog.IsDisposed || stop.IsCancellationRequested) return;
                        refresh.Enabled=search.Enabled=true;
                        if (error!=null) { status.Text="读取失败："+error; return; }
                        rows=result; admin=allowed; contacts.Visible=admin; render();
                    });
                });
            };
            refresh.Click+=delegate { load(); };
            dialog.Shown+=delegate { load(); };
            ThemeDialog(dialog); dialog.ShowDialog(this);
        }
    }
}
