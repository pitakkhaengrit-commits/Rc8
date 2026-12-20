namespace R8C.Core;

public sealed record FlashProgress(string Phase, int BytesSent = 0, int TotalBytes = 0,
    double Percentage = 0, double SpeedKbs = 0, double EtaSeconds = 0, int Countdown = 0);

public sealed record FlashResult(bool Success, int EcuType, int Bytes, string Message);

/// <summary>
/// C# translation of reference/write.mjs. Commands and checksums follow the supplied
/// JavaScript source. Use only with a verified full ROM for the connected ECU.
/// </summary>
public sealed class HondaFlashEngine(IEcuTransport transport)
{
    private volatile bool _abort;
    private volatile bool _busy;
    private byte[]? _keepAlive;
    public string EcmId { get; set; } = "-";
    public event Action<string>? Status;
    public event Action<string>? Error;
    public event Action<FlashProgress>? Progress;

    private static byte[] B(params byte[] a) => a;
    private static bool SumZero(ReadOnlySpan<byte> a) { int s=0; foreach(var x in a) s=(s+x)&255; return s==0; }
    private async Task<byte[]?> Send(byte[] cmd, int echoLen=0, int preDelay=0, int timeout=0, CancellationToken ct=default)
    {
        if (!transport.IsConnected) return null;
        if(echoLen<=0) echoLen=cmd.Length;
        await transport.PurgeAsync();
        try { await transport.SendAsync(cmd.AsMemory(0, Math.Min(echoLen,cmd.Length)),ct); } catch { return null; }
        if(preDelay>0) await Task.Delay(preDelay,ct);
        long start=Environment.TickCount64; int replyLen=0; var rx=new List<byte>();
        int limit=timeout>0?timeout:50+echoLen*2;
        while(Environment.TickCount64-start<limit)
        {
            ct.ThrowIfCancellationRequested();
            var part=await transport.ReceiveAsync(256,8,ct); if(part.Length>0) rx.AddRange(part);
            if(replyLen==0 && rx.Count>=echoLen+2) { replyLen=rx[echoLen+1]; if(replyLen==0||replyLen>200){await transport.PurgeAsync();return null;} }
            if(replyLen>0 && rx.Count-echoLen==replyLen)
            {
                var r=rx.Skip(echoLen).Take(replyLen).ToArray(); await transport.PurgeAsync(); return SumZero(r)?r:null;
            }
            await Task.Delay(1,ct);
        }
        await transport.PurgeAsync(); return null;
    }
    private static byte CsHonda(byte[] a,int len,int start=0) { int s=0; for(int i=start;i<start+len&&i<a.Length;i++)s+=a[i]; return (byte)((-s)&255); }
    private static byte Cs8(byte[] a,int len,int start=0) { int s=0;for(int i=start;i<start+len&&i<a.Length;i++)s+=a[i];return (byte)(255-(((s-1)>>8)&255)); }
    private static bool At(byte[] b,int o,byte[] sig)=>o>=0&&o+sig.Length<=b.Length&&b.AsSpan(o,sig.Length).SequenceEqual(sig);
    private static string Hex(int x)=>x.ToString("X");
    public (int EcuType,string StartOffset) DetectEcuType(byte[] b)
    {
        int n=b.Length; byte[] zz={90,90,90,90}, shin={17,18,19,20,21,21,23},sv8={83,86,56,53,48},sh8={83,72,56,53,48},a5={165,165,165,165,0},ff2={255,255,170,170},ff7={255,255,255,170,170,170,170};
        if(At(b,n-4,zz)){bool has=false;for(int i=0;i<n-shin.Length;i++){if(At(b,i,shin))has=true;if(At(b,i,sv8))return(3,"10000");if(At(b,i,sh8))return n>40965&&At(b,40960,a5)?(5,"A000"):(4,"10000");}if(has)return(3,"10000");}
        if((n==57344||n==32768)&&At(b,n-4,ff2))return(1,KeihinStart(n));
        if(n==262144&&At(b,n-7,ff7))return(2,"8000");
        return(0,KeihinStart(n));
    }
    private static string KeihinStart(int n)=>n switch{49152=>"4000",57344=>"0",65536=>"8000",98304=>"8000",131072=>"E0000",_=>"0"};
    public (string StartOffset,string ChecksumOffset) GetAutoOffsets(byte[] b)
    {
        int n=b.Length;var d=DetectEcuType(b);if(d.EcuType>=3)return("auto","auto");
        bool tail(byte[] s)=>At(b,n-s.Length,s);
        byte[] a={255,255,255,0,0,0,0},bb={255,255,255,170,170,170,170},c={255,255,255,255,255,255,255};
        if(n==49152)return("4000","7600");if(n==57344)return("0","DFEF");if(n==65536||n==98304)return("8000","0");if(n==131072)return("E0000","B000");
        if(n<262144)return(d.StartOffset,"0");if(n==262144&&(tail(a)||tail(bb)||tail(c)))return("0","3FFF8");
        if(n==524288&&tail(c))return("0","7FFF8");if(n==1048576)return("0",tail(bb)?"FFFF8":"7FFF8");return(d.StartOffset,"0");
    }
    private static byte[] KeihinChecksum(byte[] input,int off)
    {var b=(byte[])input.Clone();if(off<0||off>=b.Length)throw new ArgumentOutOfRangeException(nameof(off));int s=0;if(off!=0){for(int i=0;i<off;i++)s=(s+b[i])&255;for(int i=off+1;i<b.Length;i++)s=(s+b[i])&255;}else for(int i=1;i<b.Length;i++)s=(s+b[i])&255;b[off]=(byte)((256-s)&255);return b;}
    private static byte[] ShindengenChecksum(byte[] input)
    {
        var b=(byte[])input.Clone();byte[] sig={17,18,19,20,21,21,23};int at=-1;
        for(int i=0;i<=b.Length-sig.Length;i++)if(At(b,i,sig)){at=i;break;}if(at<0)return b;
        for(int i=at+sig.Length;i<b.Length-6;i++)if(b[i]==208&&b[i+1]==7)
        {int baseAt=i;if(((i-(i+((i-4)>>31&3)-4&-4))==6))baseAt=i-6;
         if(baseAt>=4){uint s1=0,s2=0;for(int k=0;k+3<baseAt-4;k+=4)s1=unchecked(s1+BitConverter.ToUInt32(b,k));for(int k=baseAt;k+3<b.Length;k+=4)s2=unchecked(s2+BitConverter.ToUInt32(b,k));uint cs=unchecked(0u-(s1+s2));BitConverter.GetBytes(cs).CopyTo(b,baseAt-4);}break;}return b;
    }
    private static (bool Ok,byte Hi,byte Lo) CalcKey(byte[] bin,int sh,int sl,bool recovery)
    {
        byte[] sig=recovery?new byte[]{145,145,13,0,158,141}:new byte[]{17,18,19,20,21,21,23};
        int seed=((sh&255)<<8)|(sl&255);
        for(int i=0;i<bin.Length-sig.Length-10;i++)
        {int p=recovery?i+6:i;if(!At(bin,p,sig))continue;if(recovery){int a=bin[i+1]<<8|bin[i],bb=bin[i+3]<<8|bin[i+2],cc=bin[i+5]<<8|bin[i+4];int k=(bb*((seed+a)&65535))&65535;int r=cc>0?(k+seed%cc)&65535:(k+seed)&65535;return(true,(byte)(r>>8),(byte)r);}
         int q=i+sig.Length;while(q<bin.Length-10){if(bin[q+8]==238&&(bin[q+9]==0||bin[q+9]==255)){int a=bin[q+1]<<8|bin[q],bb=bin[q+3]<<8|bin[q+2],cc=bin[q+5]<<8|bin[q+4];int k=(bb*((seed+a)&65535))&65535;int r=cc>0?(k+seed%cc)&65535:(k+seed)&65535;return(true,(byte)(r>>8),(byte)r);}q++;}}
        return(false,0,0);
    }
    public void Abort()=>_abort=true;
    private async Task<bool> KeihinPreWrite(CancellationToken ct)
    {
        byte[] i1={125,8,1,2,80,71,77,148},i2={125,8,1,3,45,70,73,187},c2={126,5,1,2,122},c3={126,7,1,3,0,0,119},c11={126,11,1,11,0,0,0,255,255,255,110},c14={126,7,1,14,1,144,219},erase={126,6,1,4,255,120},start={126,5,1,5,119},ka={126,6,1,1,0,122};
        var r=await Send(i1,ct:ct);if(r==null){await Task.Delay(500,ct);r=await Send(i1,ct:ct);}if(r!=null)await Send(i2,ct:ct);await Task.Delay(200,ct);await Send(ka,ct:ct);
        for(int i=0;i<10;i++){if(_abort)return false;Status?.Invoke($"รอ... {10-i}s");Progress?.Invoke(new("pre-write",Countdown:10-i));await Task.Delay(1000,ct);}Progress?.Invoke(new("pre-write"));await Task.Delay(500,ct);
        Status?.Invoke("เตรียม Keihin...");await Send(c2,preDelay:250,ct:ct);await Send(c3,ct:ct);await Send(ka,ct:ct);await Send(c11,ct:ct);await Send(ka,ct:ct);await Send(c14,ct:ct);
        r=await Send(erase,ct:ct);if(r==null||r.Length<4||r[3]!=0){Error?.Invoke("ลบล้มเหลว (Keihin Erase)");return false;}await Task.Delay(2000,ct);
        r=await Send(start,preDelay:250,ct:ct);if(r==null||r.Length<4||r[3]!=0){Error?.Invoke(r is {Length:>3}&&r[3]==250?"ECU ถูกล็อก — ต้องใช้ Recovery Mode":"เริ่มเขียนล้มเหลว (Keihin Start)");return false;}await Send(ka,ct:ct);return true;
    }
    private async Task<bool> ShindengenPreWrite(byte[] bin,int et,bool recovery,CancellationToken ct)
    {
        byte[] i1={123,8,2,2,80,25,118,154},i2={123,8,2,3,37,55,134,150},seed={123,5,2,4,122},key={123,7,2,5,0,0,0},c1={124,6,2,1,0,123},c11={124,11,2,11,0,0,0,255,255,255,111},c14={124,7,2,14,1,0,108},erase={124,6,2,4,255,121},start={124,5,2,5,120};
        const int t=150;await Send(i1,preDelay:t,ct:ct);await Send(i2,preDelay:t,ct:ct);
        for(int i=0;i<10;i++){if(_abort)return false;Status?.Invoke($"Seed-Key... {10-i}s");Progress?.Invoke(new("pre-write",Countdown:10-i));await Task.Delay(1000,ct);}Progress?.Invoke(new("pre-write"));await Task.Delay(500,ct);
        var r=await Send(seed,preDelay:t,ct:ct);if(r==null||r.Length<6||r[1]!=7||r[3]!=0){Error?.Invoke("Seed-Key ล้มเหลว — ECM ไม่ตอบ");return false;}
        bool hybrid=!recovery&&bin.Length==786432&&bin.Length>=16794&&bin[16790]==86&&bin[16791]==50&&bin[16792]==49&&bin[16793]==49;
        var k=CalcKey(bin,r[4],r[5],recovery||hybrid);if(!k.Ok){Error?.Invoke("คำนวณ Key ไม่ได้ — ไฟล์ BIN อาจไม่ตรงรุ่น ECU");return false;}
        key[4]=k.Hi;key[5]=k.Lo;key[6]=CsHonda(key,key[1]-1);r=await Send(key,preDelay:t,ct:ct);
        if(r==null||r.Length<4||r[1]!=5||r[3]!=0){Error?.Invoke("Seed-Key ไม่ตรง — ID หรือไฟล์ BIN ผิดรุ่น");return false;}
        Status?.Invoke("เตรียม Shindengen...");await Send(c1,preDelay:t,ct:ct);await Send(c11,preDelay:t,ct:ct);await Send(c14,preDelay:t,ct:ct);
        r=await Send(erase,preDelay:t,ct:ct);if(r==null||r.Length<4||r[3]!=0){Error?.Invoke("ลบล้มเหลว (Shindengen Erase)");return false;}await Task.Delay(2000,ct);
        r=await Send(start,preDelay:t,ct:ct);if(r==null||r.Length<4||r[3]!=0){Error?.Invoke("เริ่มเขียนล้มเหลว (Shindengen Start)");return false;}return true;
    }
    private async Task<bool> WriteFlash(byte[] data,int startOff,int et,CancellationToken ct)
    {
        int len=data.Length,chunkSize=128,step=8,addr=startOff/16,chunk=0,chunks=len/128;bool skip=true;int pre=0;byte[] pkt=new byte[256];pkt[0]=126;pkt[1]=139;pkt[2]=1;pkt[3]=6;
        if(et==1){chunkSize=64;step=4;chunks=len/64;pkt[1]=75;skip=false;}else if(et==2)skip=false;else if(et>=3){pkt[0]=124;pkt[2]=2;chunk=startOff/128;skip=et==3;pre=150;}
        byte[] blank=Enumerable.Repeat((byte)255,128).ToArray(),flush={126,5,1,7,117};long t0=Environment.TickCount64,last=0;int retries=0;
        while(chunk<chunks)
        {
            if(_abort){Error?.Invoke($"ยกเลิกที่ chunk {chunk}/{chunks}");return false;}
            pkt[4]=(byte)(addr>>8);pkt[5]=(byte)addr;Array.Copy(data,chunk*chunkSize,pkt,6,chunkSize);int next;
            next=addr+step;
            if(skip){
                for(int k=1;k<chunks-chunk;k++){
                    int o=(chunk+k)*chunkSize;
                    if(!data.AsSpan(o,chunkSize).SequenceEqual(blank.AsSpan(0,chunkSize))){next=addr+k*step;chunk+=k-1;break;}
                    if(chunk+k+1==chunks) chunk+=k;
                }
            }
            if(chunk+1==chunks)next=0;int tail=6+chunkSize;pkt[tail]=(byte)(next>>8);pkt[tail+1]=(byte)next;pkt[tail+2]=Cs8(pkt,chunkSize+4,4);pkt[tail+3]=CsHonda(pkt,chunkSize+4,4);pkt[tail+4]=CsHonda(pkt,pkt[1]-1);
            var reply=await Send(pkt,pkt[1],pre,ct:ct);
            if(reply!=null){if(reply.Length>1&&reply[1]==5){if(chunkSize==64&&(chunk+1)%2==0){await Send(flush,5,ct:ct);await Task.Delay(100,ct);}addr=next;chunk++;long el=Environment.TickCount64-t0;if(el-last>30||chunk==chunks){last=el;double sent=chunk*(double)chunkSize,total=chunks*(double)chunkSize,secs=el/1000.0,spd=secs>0.1?sent/1024/secs:0;Progress?.Invoke(new("writing",(int)sent,(int)total,sent/total*100,spd,spd>0?(total-sent)/1024/spd:0));}retries=0;}
                else if(reply.Length>5&&reply[1]==7){if(reply[4]==0&&reply[5]==0){if(++retries>2){Error?.Invoke($"ECU error ที่ chunk {chunk}");return false;}continue;}Error?.Invoke($"ECU fatal error ที่ chunk {chunk}");return false;}
                else {Error?.Invoke($"ECU ตอบไม่คาดคิดที่ chunk {chunk}");return false;}}
            else {if(et==0&&chunk==0&&chunkSize==128){chunkSize=64;step=4;chunks=len/64;addr=startOff/16;skip=false;pkt[0]=126;pkt[1]=75;pkt[2]=1;pkt[3]=6;continue;}if(++retries>3){Error?.Invoke($"เขียนล้มเหลวที่ chunk {chunk} — ไม่ตอบสนอง");return false;}continue;}
        }
        if(et>=3){await Send(B(124,5,2,8,117),5,pre,ct:ct);await Task.Delay(1000,ct);await Send(B(124,5,2,9,116),5,pre,ct:ct);await Task.Delay(1000,ct);await Send(B(124,5,2,10,115),5,pre,ct:ct);await Task.Delay(1000,ct);await Send(B(124,5,2,12,113),5,pre,ct:ct);await Task.Delay(3000,ct);await Send(B(124,5,2,13,112),5,pre,800,ct);return true;}
        byte[] ka={126,6,1,1,0,122};if(chunkSize==64){await Send(flush,5,ct:ct);await Task.Delay(100,ct);}await Send(B(126,5,1,8,116),5,ct:ct);await Task.Delay(300,ct);await Send(ka,5,ct:ct);await Send(B(126,5,1,9,115),5,ct:ct);await Task.Delay(300,ct);await Send(ka,5,ct:ct);await Send(B(126,5,1,10,114),5,ct:ct);await Task.Delay(300,ct);await Send(ka,5,ct:ct);await Send(B(126,5,1,12,112),5,ct:ct);await Task.Delay(300,ct);
        bool good(byte[]? r)=>r!=null&&r.Length>3&&(r[3]==15||r[3]==13);for(int a=1;a<=3;a++){var r1=await Send(ka,5,timeout:800,ct:ct);var r2=good(r1)?await Send(B(126,5,1,13,111),5,timeout:800,ct:ct):null;if(good(r1)&&good(r2))break;if(a<3){await Task.Delay(300,ct);await Send(ka,5,ct:ct);await Send(B(126,5,1,12,112),5,ct:ct);await Task.Delay(300,ct);}}return true;
    }
    public async Task<FlashResult> FlashAsync(byte[] image,string? startOffsetHex=null,string? checksumOffsetHex=null,CancellationToken ct=default)
    {
        if(_busy)return new(false,0,0,"กำลังแฟลชอยู่");if(!transport.IsConnected)return new(false,0,0,"ยังไม่เชื่อมต่อ ECM");if(image.Length==0)return new(false,0,0,"ไม่มีไฟล์ให้แฟลช");
        _busy=true;_abort=false;int et=0;
        try
        {
            var det=DetectEcuType(image);et=det.EcuType;var auto=GetAutoOffsets(image);
            string so=!string.IsNullOrWhiteSpace(startOffsetHex)&&!startOffsetHex.Equals("auto",StringComparison.OrdinalIgnoreCase)?startOffsetHex:auto.StartOffset;
            string co=!string.IsNullOrWhiteSpace(checksumOffsetHex)&&!checksumOffsetHex.Equals("auto",StringComparison.OrdinalIgnoreCase)?checksumOffsetHex:auto.ChecksumOffset;
            int start=Convert.ToInt32(so,16),cs=Convert.ToInt32(co,16);Status?.Invoke($"ไฟล์ {image.Length/1024.0:F1} KB — ECU type {et}");
            string model="";for(int i=1;i<16&&i<image.Length;i++){byte c=image[i];if(c<32||c>=127)break;model+=(char)c;}if(model.Length>=3)Status?.Invoke($"รุ่นในไฟล์: {model} — ตรวจให้ตรงกับ ECM {EcmId}");
            Status?.Invoke("คำนวณ checksum...");var data=et>=3?ShindengenChecksum(image):KeihinChecksum(image,cs);
            Status?.Invoke("เตรียมเขียน...");bool ready=et>=3?await ShindengenPreWrite(data,et,EcmId.Length>=4&&EcmId.EndsWith("0000"),ct):await KeihinPreWrite(ct);
            if(!ready)return new(false,et,0,"เตรียมเขียนไม่สำเร็จ");
            Status?.Invoke("กำลังเขียนข้อมูล...");bool ok=await WriteFlash(data,start,et,ct);return new(ok,et,ok?data.Length:0,ok?"เขียนเสร็จ":"เขียนล้มเหลว");
        }
        catch(Exception ex){Error?.Invoke(ex.Message);return new(false,et,0,ex.Message);}
        finally{_busy=false;}
    }
}
