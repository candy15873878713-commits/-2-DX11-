using NAudio.Wave;
using System.Threading;

namespace Client.MirSounds;

// 原创程序化声音，与原战斗音效共用混音器；固定内存、无音频文件依赖。
// 每个采样平滑调整音量与音色，避免播放切换时爆音。
internal sealed class WeatherAmbience : ISampleProvider
{
    public WaveFormat WaveFormat {get;} = WaveFormat.CreateIeeeFloatWaveFormat(44100,2);
    private int requested;
    private readonly float[] gains=new float[10];
    private uint random=0x5A17C3D2;
    private float low,slow;
    private double phase;
    private float right;
    private bool pendingRight;
    internal void Set(int mode,int amount)
    {
        mode=Math.Clamp(mode,0,9); amount=Math.Clamp(amount,0,100);
        Volatile.Write(ref requested,(mode<<8)|amount);
    }
    private float Noise()
    {
        random ^= random<<13; random ^= random>>17; random ^= random<<5;
        return (random>>8)/8388608f-1f;
    }
    public int Read(float[] buffer,int offset,int count)
    {
        int state=Volatile.Read(ref requested),mode=state>>8;
        float amount=(state&255)/100f;
        for(int i=0;i<count;i++)
        {
            if(pendingRight) {buffer[offset+i]=right;pendingRight=false;continue;}
            bool audible=false;
            for(int k=2;k<=9;k++)
            {
                float target=k==mode ? amount : 0;
                gains[k]+=(target-gains[k])*.00012f;
                if(target==0 && gains[k]<.00001f) gains[k]=0;
                audible|=gains[k]>0;
            }
            float sample=0;
            if(audible)
            {
                float noise=Noise();
                low+=(noise-low)*.025f;
                slow+=(noise-slow)*.001f;
                phase+=1.0/44100;
                if(phase>=120)phase-=120;
                float wind=low*(.55f+.45f*(float)Math.Sin(phase*Math.PI*.5));
                float fine=noise-low;
                float chime=(float)(Math.Sin(phase*2*Math.PI*440)+.4*Math.Sin(phase*2*Math.PI*660))*.012f
                    *(float)Math.Pow(Math.Max(0,Math.Sin(phase*Math.PI*.2)),10);
                float rumble=slow*2*(.55f+.45f*(float)Math.Sin(phase*Math.PI*.25));
                sample=gains[2]*(wind*.07f+chime)+gains[3]*(fine*.095f+wind*.035f)
                    +gains[4]*wind*.055f+gains[5]*wind*.045f
                    +gains[6]*(fine*.08f+rumble*.14f)+gains[7]*(wind*.035f+chime*.7f)
                    +gains[8]*(wind*.055f+chime*.55f)+gains[9]*(wind*.04f+chime);
            }
            buffer[offset+i]=Math.Clamp(sample,-.22f,.22f);
            right=buffer[offset+i];
            pendingRight=true;
        }
        return count;
    }
}
