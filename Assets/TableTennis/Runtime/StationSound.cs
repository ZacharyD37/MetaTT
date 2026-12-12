using UnityEngine;
namespace TableTennis {
 [RequireComponent(typeof(AudioSource))] public sealed class StationSound : MonoBehaviour {
  AudioSource source; AudioClip clip;
  void Awake(){source=GetComponent<AudioSource>();source.playOnAwake=false;source.spatialBlend=1;source.minDistance=.4f;source.maxDistance=7;source.dopplerLevel=0;var samples=new float[2205];for(int i=0;i<samples.Length;i++){float t=i/44100f;samples[i]=.18f*Mathf.Sin(2*Mathf.PI*880*t)*Mathf.Exp(-t*80)*Mathf.Min(1,i/30f);}clip=AudioClip.Create("Workshop confirmation",samples.Length,1,44100,false);clip.SetData(samples,0);}
  public void Play(float pitch=1){if(source==null||clip==null)return;source.pitch=pitch;source.PlayOneShot(clip,.5f);}
  void OnDestroy(){if(clip!=null)Destroy(clip);}
 }
}