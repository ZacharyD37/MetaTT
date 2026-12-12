using UnityEngine;
namespace TableTennis {
 public sealed class LampDust : MonoBehaviour {
  public Light source; public ParticleSystem dust;
  void OnEnable(){if(dust!=null&&!dust.isPlaying)dust.Play();}
  void LateUpdate(){if(source==null||dust==null)return;var emission=dust.emission;emission.enabled=source.enabled&&source.intensity>.01f;transform.SetPositionAndRotation(source.transform.position,source.transform.rotation);var main=dust.main;main.startColor=new Color(source.color.r,source.color.g,source.color.b,Mathf.Clamp(source.intensity*.32f,.25f,.58f));}
 }
}