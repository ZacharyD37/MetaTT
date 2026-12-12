using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace TableTennis {
 public sealed class ServingMachine : MonoBehaviour {
  public const float MinimumSpeed=6f, MaximumSpeed=7.2f;
  // rad/s each way: 60 turns a second. The table takes 70 to 100 rad/s off a sliding ball's backspin at the
  // bounce, so the 180 of before reached the player as 9 turns a second: too little to practise a push against.
  public const float MaximumSpin=377f;
  public const float FloorVisibilitySeconds=1.5f;
  public Transform muzzle,aimHead,table; public Rigidbody[] balls; public Transform[] wheels;
  public TMP_Text statusLabel,speedLabel,spinLabel,targetLabel; public Slider speedControl,spinControl;
  public Image[] targetButtons; public Renderer indicator; public StationSound sound; public GameObject welcome;
  public float interval=2.2f; public bool Running {get;private set;} public int LaunchCount {get;private set;}
  public int TargetIndex {get;private set;}=4; public float Speed {get;private set;}=6; public float Spin {get;private set;}
  AudioSource motor;AudioClip motorClip;
  float nextLaunch; float[] ages; Vector3 velocity,omega; bool solution;
  MaterialPropertyBlock block; static readonly Color Selected=new Color(.18f,.65f,.75f), Idle=new Color(.14f,.22f,.28f);
  void Awake(){ages=new float[balls.Length];block=new MaterialPropertyBlock();var speaker=new GameObject("Motor sound");speaker.transform.SetParent(transform,false);motor=speaker.AddComponent<AudioSource>();motor.spatialBlend=1;motor.minDistance=.25f;motor.maxDistance=5;motor.loop=true;motor.playOnAwake=false;motor.volume=.16f;motor.dopplerLevel=0;var samples=new float[4800];for(int i=0;i<samples.Length;i++){float t=i/24000f;samples[i]=.16f*Mathf.Sin(2*Mathf.PI*120*t)+.06f*Mathf.Sin(2*Mathf.PI*240*t);}motorClip=AudioClip.Create("Serving motor",samples.Length,1,24000,false);motorClip.SetData(samples,0);motor.clip=motorClip;}
  void Start(){foreach(var b in balls)b.gameObject.SetActive(false);spinControl.minValue=-MaximumSpin;spinControl.maxValue=MaximumSpin;speedControl.onValueChanged.AddListener(SetSpeed);spinControl.onValueChanged.AddListener(SetSpin);Recalculate();}
  void OnDestroy(){if(motorClip!=null)Destroy(motorClip);speedControl.onValueChanged.RemoveListener(SetSpeed);spinControl.onValueChanged.RemoveListener(SetSpin);}
  void OnDisable(){Running=false;if(motor!=null)motor.Stop();}
  void OnApplicationPause(bool paused){if(paused)StopServing();}
  public Vector3 Target => table.TransformPoint(new Vector3((TargetIndex%3-1)*.48f,.78f,-.5f-(TargetIndex/3)*.31f));
  public void SetSpeed(float value){Speed=Mathf.Clamp(value,MinimumSpeed,MaximumSpeed);Recalculate();}
  public void SetSpin(float value){Spin=Mathf.Clamp(value,-MaximumSpin,MaximumSpin);Recalculate();}
  public void SelectTarget(int index){TargetIndex=Mathf.Clamp(index,0,8);Recalculate();sound.Play();}
  public void StartServing(){if(welcome!=null&&welcome.activeInHierarchy)return;Recalculate();if(!solution||Running)return;Running=true;motor.Play();nextLaunch=Time.time+.8f;Refresh();sound.Play(1.3f);}
  public void StopServing(){Running=false;if(motor!=null)motor.Stop();Refresh();if(sound!=null)sound.Play(.8f);}
  public void DismissWelcome(){welcome.SetActive(false);sound.Play();}
  void Update(){
   for(int i=0;i<balls.Length;i++){
    if(!balls[i].gameObject.activeSelf)continue;
    var ball=balls[i].GetComponent<TableTennisBall>();
    if(ball.IsHeld){ages[i]=0;ball.ClearFloorContact();continue;}
    ages[i]+=Time.deltaTime;
    bool finished=ball.HasTouchedFloor&&Time.time-ball.FirstFloorContactTime>=FloorVisibilitySeconds;
    bool escaped=balls[i].position.y<-2f||Vector3.Distance(balls[i].position,table.position)>25f||ages[i]>20f;
    if(finished||escaped)balls[i].gameObject.SetActive(false);
   }
   if(Running&&Time.time>=nextLaunch){nextLaunch=Time.time+interval;Launch();}
   if(Running)foreach(var wheel in wheels)wheel.Rotate(Vector3.up,720*Time.deltaTime,Space.Self);
  }
  void Launch(){for(int i=0;i<balls.Length;i++){if(balls[i].gameObject.activeSelf)continue;var b=balls[i];b.gameObject.SetActive(true);b.GetComponent<TableTennisBall>().ClearFloorContact();b.isKinematic=false;b.position=muzzle.position;b.rotation=Quaternion.identity;b.linearVelocity=velocity;b.angularVelocity=omega;b.WakeUp();ages[i]=0;LaunchCount++;sound.Play(.65f);return;}}
  void Recalculate(){solution=Solve(muzzle.position,Target,Speed,Spin,table.position.z,out velocity,out omega,out _);if(!solution){Running=false;if(motor!=null)motor.Stop();}
   if(solution&&aimHead!=null)aimHead.rotation=Quaternion.LookRotation(velocity.normalized,Vector3.up);Refresh();}
  void Refresh(){if(statusLabel==null)return;statusLabel.text=!solution?"Adjust controls: target outside range":Running?"RUNNING  /  one ball every 2.2 s":"STOPPED";
   speedLabel.text="SPEED   "+Speed.ToString("0.0")+" m/s";spinLabel.text="SPIN   "+(Mathf.Abs(Spin)<1?"None":(Spin>0?"Topspin  ":"Backspin  ")+Mathf.Abs(Spin/6.283185f).ToString("0")+" rev/s");
   targetLabel.text="LANDING   "+new[]{"Left","Centre","Right"}[TargetIndex%3]+" / "+new[]{"Short","Middle","Deep"}[TargetIndex/3];
   for(int i=0;i<targetButtons.Length;i++)targetButtons[i].color=i==TargetIndex?Selected:Idle;
   if(indicator!=null){indicator.GetPropertyBlock(block);block.SetColor("_BaseColor",Running?Color.green:new Color(1,.35f,.05f));block.SetColor("_EmissionColor",Running?Color.green*.8f:Color.black);indicator.SetPropertyBlock(block);}}
  // Match the ball's drag, lift, spin decay and fixed physics step. Solve elevation for first table contact.
  public static bool Solve(Vector3 start,Vector3 target,float speed,float spin,float netZ,out Vector3 velocity,out Vector3 omega,out Vector3 landing){
   Vector3 direction=Vector3.ProjectOnPlane(target-start,Vector3.up).normalized;omega=Vector3.Cross(Vector3.up,direction)*spin;
   float distance=Vector3.ProjectOnPlane(target-start,Vector3.up).magnitude;float best=float.MaxValue;velocity=Vector3.zero;landing=start;float bestNet=0;
   float previousAngle=-45,previousError=0;bool havePrevious=false;
   for(float angle=-45;angle<=70;angle+=1){
    var v=(direction*Mathf.Cos(angle*Mathf.Deg2Rad)+Vector3.up*Mathf.Sin(angle*Mathf.Deg2Rad))*speed;
    var p=Predict(start,v,omega,target.y,netZ,out float net);
    float error=Vector3.Dot(p-start,direction)-distance;
    if(havePrevious&&error*previousError<=0){
     float low=previousAngle,high=angle;
     for(int j=0;j<15;j++){float mid=(low+high)*.5f;var mv=(direction*Mathf.Cos(mid*Mathf.Deg2Rad)+Vector3.up*Mathf.Sin(mid*Mathf.Deg2Rad))*speed;var mp=Predict(start,mv,omega,target.y,netZ,out _);float me=Vector3.Dot(mp-start,direction)-distance;if(me*previousError>0)low=mid;else high=mid;}
     float a=(low+high)*.5f;v=(direction*Mathf.Cos(a*Mathf.Deg2Rad)+Vector3.up*Mathf.Sin(a*Mathf.Deg2Rad))*speed;p=Predict(start,v,omega,target.y,netZ,out net);
    }
    float miss=Vector3.Distance(p,target);
    if(net>.9475f&&miss<best){best=miss;velocity=v;landing=p;bestNet=net;if(miss<.002f)return true;}
    previousAngle=angle;previousError=error;havePrevious=true;
   }
   return best<.025f&&bestNet>.9475f;
  }
  public static Vector3 Predict(Vector3 position,Vector3 velocity,Vector3 spin,float planeY,float netZ,out float netHeight){
   const float dt=1f/180f;const float drag=.5f*TableTennisBall.AirDensity*TableTennisBall.DefaultDragCoefficient*Mathf.PI*.02f*.02f/TableTennisBall.MassKilograms;
   netHeight=0;
   for(int i=0;i<720;i++){
    Vector3 old=position;
    velocity+=(Physics.gravity-drag*velocity.magnitude*velocity+TableTennisBall.CalculateSpinLift(velocity,spin)/TableTennisBall.MassKilograms)*dt;
    spin*=1-.05f*dt;position+=velocity*dt;
    if((old.z-netZ)*(position.z-netZ)<=0&&Mathf.Abs(position.z-old.z)>.00001f)netHeight=Mathf.Lerp(old.y,position.y,(netZ-old.z)/(position.z-old.z));
    if(position.y<=planeY&&velocity.y<0)return Vector3.Lerp(old,position,(old.y-planeY)/(old.y-position.y));
   }return position;
  }
 }
}