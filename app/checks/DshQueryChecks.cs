using System;
using System.Collections.Generic;
using System.Globalization;
using System.Diagnostics;
using System.Text;
using System.Windows.Forms;
using System.IO;

namespace Nest {
    internal sealed partial class Room {
        void CheckDshQueries(){DshActivity.CheckQueries(Require);}
    }

    internal sealed partial class DshActivity {
        // Synthetic process for exercising pipe shutdown without invoking dsh or zstd.
        internal static int PipeFixture(string mode){
            if(mode=="blocked"){System.Threading.Thread.Sleep(5000);return 2;}
            if(mode!="ready")return 1;
            try{
                using(var input=Console.OpenStandardInput())input.CopyTo(Stream.Null);
                byte[] line=Encoding.ASCII.GetBytes("{\"type\":\"turn/start\",\"seq\":1,\"time\":1700000000001,\"data\":{\"turn\":1}}\n");
                using(var output=Console.OpenStandardOutput())output.Write(line,0,line.Length);
                return 0;
            }catch(IOException){return 2;}
        }
        static void CheckPipes(Action<bool,string> require){
            foreach(var mode in new[]{"ready","blocked"}){
                var info=new ProcessStartInfo(Application.ExecutablePath,"--test-pipes "+mode){
                    UseShellExecute=false,CreateNoWindow=true,RedirectStandardInput=true,
                    RedirectStandardOutput=true,RedirectStandardError=true
                };
                var cursor=new Cursor();
                using(var child=new Process{StartInfo=info}){
                    bool timeout=false;
                    try{DecodePipes(child,new byte[MaxInput],cursor,"test",mode=="ready"?4000:300);}
                    catch(TimeoutException){timeout=true;}
                    if(mode=="ready")require(!timeout&&cursor.Signal!=null&&cursor.Signal.State==JobState.Running&&child.HasExited,
                        "dsh private process drains input and delivers valid metadata");
                    else require(timeout&&child.HasExited&&cursor.Signal==null,"dsh timeout cleans up blocked child and pipes");
                }
            }
        }
        // Exercise the production queue and event parser without requiring a decoder or touching dsh.
        internal static void CheckQueries(Action<bool,string> require){
            CheckPipes(require);
            var now=Epoch.AddMilliseconds(1800000000000L);
            var reader=new DshActivity();
            var files=new List<Input>();
            var data=new Dictionary<string,Cursor>();
            int reads=0;
            Func<Input,Cursor,Cursor> read=(file,prior)=>{
                reads++;
                if(data[file.Name]==null)throw new IOException();
                return data[file.Name].Copy();
            };
            Func<int,WorkSignal> poll=n=>reader.Sample(files,now,false,read,n);
            Action<int,string,int> emit=(index,kind,age)=>{
                var file=files[index];file.Length++;
                long ms=1800000000000L-age;
                var cursor=data[file.Name]??(data[file.Name]=new Cursor());
                cursor.Event("{\"type\":\""+kind+"\",\"seq\":1,\"time\":"+ms.ToString(CultureInfo.InvariantCulture)+
                    ",\"data\":{\"turn\":1,\"reason\":{\"kind\":\"completed\"}}}",file.Source);
            };
            for(int i=0;i<7;i++){
                string name="sample"+i;
                files.Add(new Input{Name=name,Folder=name,Written=now.AddSeconds(-i),Source=i==5?"cli":"desktop"});
                data[name]=new Cursor();
                emit(i,i==6?"turn/start":"turn/end",10000+i);
            }
            require(poll(5).State==JobState.Unknown&&reads==5,"dsh partial scan defers a newer completion");
            emit(0,"turn/end",8000);
            var a=poll(2);
            require(a.State==JobState.Running&&a.Via=="desktop"&&reads==7,
                "dsh older seventh conversation is not starved by newer writes");
            poll(2);int cold=reads;
            require(poll(2).Key==a.Key&&reads==cold,"dsh unchanged streams are not decompressed again");
            emit(5,"turn/start",7000);
            var both=poll(12);
            emit(6,"turn/end",6000);
            var b=poll(12);
            require(both.Via=="cli"&&both.Key==a.Key&&b.State==JobState.Running&&b.Key==a.Key,
                "dsh overlapping desktop and CLI turns stay busy through the first completion");
            emit(6,"turn/start",5000);emit(6,"approval/asked",4000);emit(5,"step/start",3000);
            require(poll(12).State==JobState.Waiting,"dsh parallel approval takes priority over a newer running step");
            emit(6,"approval/decided",2000);emit(5,"turn/end",1500);
            require(poll(12).State==JobState.Running,"dsh approval decision resumes work despite another completion");
            emit(6,"turn/end",1000);
            require(poll(12).State==JobState.Done&&reader.Sample(files,now,true,read,12).State==JobState.Unknown,
                "dsh completion requires both roots to be readable");
            data[files[6].Name]=null;files[6].Length++;
            var broken=poll(12);int failedReads=reads;
            require(broken.State==JobState.Unknown&&poll(12).State==JobState.Unknown&&reads==failedReads,
                "dsh failed decoder and retry cannot reuse cached success");
            emit(6,"turn/start",900);
            var recovered=poll(12);
            emit(6,"turn/end",700);emit(5,"turn/start",900);
            var swapped=poll(12);
            require(recovered.State==JobState.Running&&swapped.State==JobState.Running&&recovered.Key!=swapped.Key,
                "dsh changed streams bypass backoff and same-millisecond turns have distinct keys");
            files[6].Folder=files[5].Folder;
            require(poll(12).State==JobState.Done,"dsh compacted stream supersedes an older event from the same session");
            emit(4,"turn/start",500);
            var live=poll(12);
            var saved=files[4];
            files.RemoveAt(4);
            emit(0,"turn/end",400);
            require(poll(12).State==JobState.Unknown,"dsh losing a busy file is not a successful finish");
            data["rewritten"]=data[saved.Name];saved.Name="rewritten";
            files.Insert(4,saved);
            require(poll(12).Key==live.Key,"dsh a renamed stream keeps its session identity");
            files.RemoveAt(4);
            require(reader.Sample(files,now.AddMinutes(46),false,read,12).State==JobState.Done,
                "dsh a vanished session cannot block future results indefinitely");
        }
    }
}
