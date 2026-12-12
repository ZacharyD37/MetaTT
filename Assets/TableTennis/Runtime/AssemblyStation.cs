using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
namespace TableTennis {
 // The guided two-face assembly: place blade, glue, attach rubber, trim, turn, repeat.
 // Ported from the midterm; parts arrive through AssemblySocket snap zones.
 // Glue step: the bottle squeezes out a blob (PourGlue) and the roller spreads it (SpreadGlue), on two surfaces:
 // the blade face in the jig and the loose rubber sheet for that face. Both must be coated before the rubber goes on.
 // GlueSurface decides when each is done and what to do next; GlueStatusLabel shows it.
 public sealed class AssemblyStation : MonoBehaviour {
  public enum AssemblyStage { PlaceBlade, Glue, AttachRubber, Trim, Turning, Complete }
  public AssemblyPiece blade; public AssemblyPiece[] sheets;
  // A second blade to choose from, with its own two finished faces. Whichever blade is put in the jig becomes "blade".
  public AssemblyPiece secondBlade; public GameObject[] secondFinishedFaces;
  public AssemblySocket bladeSocket,rubberSocket; public Transform dockPose,bladeSurface;
  public Transform[] sheetSurfaces; public GameObject[] finishedFaces;
  public Renderer[] bladeGlue;
  public GlueCoating bladeCoating; public GlueCoating[] sheetCoatings;
  public GameObject[] wholeSheets,sheetCentres;
  public Transform[] redGlue,blackGlue; public Transform[] pressMarks,trimMarks; // pressMarks: left from the old rolling step, unused; kept so the scene's references stay attached
  public GameObject[] offcuts,blackOffcuts; public ParticleSystem attachmentBurst,completionBurst;
  public TMP_Text stepLabel,instructionLabel,progressLabel; public Image progressFill;
  // Glue guide: a status line per surface (a row on the panel and a label on the work mat for each),
  // the panel's checklist and its ordinary progress bar (one of the two shows), and the rubber's place on the mat.
  public GlueStatusLabel[] bladeGlueLabels,rubberGlueLabels; public GameObject glueChecklist,stepProgress; public Transform rubberPlace;
  public StationSound sound;
  public AssemblyStage Stage {get;private set;} public int Side {get;private set;}
  public float BladeCoverage => bladeCoating.Coverage; public float SheetCoverage => sheetCoatings[Side].Coverage;
  public float TrimCoverage=>Fraction(trimmed);
  public int Attachments {get;private set;}
  public int CompletionBursts {get;private set;}
  float[] trimmed; Quaternion restingDock; bool pendingDock,pendingRubber;
  const float Ready=.97f;
  const int Steps=4;                 // place blade, glue, attach rubber, trim
  GlueSurface gluedBlade,gluedSheet;   // the two surfaces of the glue step in progress
  GlueSurface lastGlued,shownGlueFocus; GlueStep shownGlueStep; float glueOnRoller;
  void Awake(){trimmed=new float[trimMarks.Length];restingDock=dockPose.localRotation;}
  void OnEnable(){bladeSocket.PieceSeated+=BladeEntered;rubberSocket.PieceSeated+=RubberEntered;}
  void OnDisable(){bladeSocket.PieceSeated-=BladeEntered;rubberSocket.PieceSeated-=RubberEntered;}
  void Start(){Refresh();}
  public bool Accepts(Transform item,bool bladeSlot)=>bladeSlot ? Stage==AssemblyStage.PlaceBlade&&(item==blade.transform||IsSecondBlade(item)) : Stage==AssemblyStage.AttachRubber&&item==sheets[Side].transform;
  bool IsSecondBlade(Transform item)=>secondBlade!=null&&item==secondBlade.transform;
  void BladeEntered(AssemblyPiece piece){
   if(Stage!=AssemblyStage.PlaceBlade)return;
   if(IsSecondBlade(piece.transform))ChooseSecondBlade();
   if(piece==blade)pendingDock=true;
  }
  // The player put the other blade in the jig: from here on it is the blade, and the rubbers go on its faces.
  void ChooseSecondBlade(){
   (blade,secondBlade)=(secondBlade,blade);
   (finishedFaces,secondFinishedFaces)=(secondFinishedFaces,finishedFaces);
  }
  void RubberEntered(AssemblyPiece piece){if(piece!=sheets[Side]||Stage!=AssemblyStage.AttachRubber)return;pendingRubber=true;Attachments++;attachmentBurst.Play();sound.Play(1.35f);}
  void Update(){if(pendingDock){pendingDock=false;blade.Locked=true;PutAwayOtherBlade();BeginGlue();Refresh();sound.Play();}
   if(pendingRubber){pendingRubber=false;sheets[Side].Locked=true;HideCoating();BeginTrim();Refresh();}
  }
  // One blade is in the jig; the one that was not chosen leaves the table.
  void PutAwayOtherBlade(){if(secondBlade!=null)secondBlade.gameObject.SetActive(false);}
  // The rubber is on. Show it as the piece being cut: its centre on the blade, the offcuts around it and the cutting guide.
  void BeginTrim(){
   Stage=AssemblyStage.Trim;
   wholeSheets[Side].SetActive(false);sheetCentres[Side].SetActive(true);
   foreach(var cut in offcuts)cut.SetActive(true);
   foreach(var mark in trimMarks)mark.gameObject.SetActive(true);
  }
  static float Fraction(float[] values){if(values==null||values.Length==0)return 0;float sum=0;foreach(float x in values)sum+=x;return sum/values.Length;}
  Transform[] BladeMarks(){var result=new Transform[bladeGlue.Length];for(int i=0;i<result.Length;i++)result[i]=bladeGlue[i].transform;return result;}
  // ---- Glue step, called by the glue bottle and the roller ----
  // Two surfaces take glue: the blade face in the jig and the rubber sheet for that face.
  void BeginGlue(){
   Stage=AssemblyStage.Glue;
   gluedBlade=new GlueSurface("BLADE",bladeCoating,bladeGlueLabels);
   gluedSheet=new GlueSurface(RubberName,sheetCoatings[Side],rubberGlueLabels);
   lastGlued=null;
  }
  string RubberName=>Side==0?"RED RUBBER":"BLACK RUBBER";
  // True if a drop of glue falling from one point to the other lands on the blade or on the rubber sheet;
  // "to" becomes the landing point.
  public bool CatchesGlue(Vector3 from,ref Vector3 to)=>Stage==AssemblyStage.Glue&&(gluedBlade.Catches(from,ref to)||gluedSheet.Catches(from,ref to));
  // Glue from the bottle lands at a point. filmArea: how much, as the square metres it would cover as a thin film.
  public void PourGlue(Vector3 point,float filmArea){
   if(Stage!=AssemblyStage.Glue)return;
   if(gluedBlade.Pour(point,filmArea))lastGlued=gluedBlade;
   else if(gluedSheet.Pour(point,filmArea))lastGlued=gluedSheet;
   else return;
   ShowGlueGuide();
  }
  // The roller's head (a cylinder, world space) spreads the glue it touches. carried: the glue on the roller.
  // The rubber can go on when both the blade and the sheet are coated.
  public bool SpreadGlue(Vector3 centre,Vector3 axis,float halfLength,float radius,ref float carried,float capacity){
   if(Stage!=AssemblyStage.Glue)return false;
   bool onBlade=gluedBlade.Spread(centre,axis,halfLength,radius,ref carried,capacity);
   bool onSheet=gluedSheet.Spread(centre,axis,halfLength,radius,ref carried,capacity);
   glueOnRoller=carried;
   if(!onBlade&&!onSheet)return false;
   lastGlued=onBlade?gluedBlade:gluedSheet;
   if(gluedBlade.Done&&gluedSheet.Done){Stage=AssemblyStage.AttachRubber;sound.Play(1.2f);Refresh();}
   else ShowGlueGuide();
   return true;
  }
  // Says what to do next: on each surface's labels, and as one sentence on the panel for the surface being worked on.
  // Called every frame while glue moves, so the sentence is only rewritten when it changes.
  void ShowGlueGuide(){
   GlueStep blade=gluedBlade.NextStep(glueOnRoller),sheet=gluedSheet.NextStep(glueOnRoller);
   gluedBlade.Show(blade);gluedSheet.Show(sheet);
   GlueSurface focus=lastGlued!=null&&!lastGlued.Done?lastGlued:gluedBlade.Done?gluedSheet:gluedBlade;
   GlueStep step=focus==gluedBlade?blade:sheet;
   if(focus==shownGlueFocus&&step==shownGlueStep)return;
   shownGlueFocus=focus;shownGlueStep=step;
   switch(step){
    case GlueStep.Squeeze:instructionLabel.text="Pick up the GLUE. Squeeze the trigger\nover the "+focus.name+".";break;
    case GlueStep.Roll:instructionLabel.text="Pick up the ROLLER. Roll the glue\nover the whole "+focus.name+".";break;
    case GlueStep.MoreGlue:instructionLabel.text="Not enough glue. Squeeze a little more\nonto the "+focus.name+".";break;
   }
  }
  // The next rubber sheet takes its place on the work mat, so the square marked RUBBER always holds the sheet to glue.
  // The black sheet is kept out of sight until its side is being built.
  void PutOnRubberPlace(AssemblyPiece sheet){
   bool outOfSight=!sheet.gameObject.activeSelf;
   if(rubberPlace!=null&&(outOfSight||!sheet.IsHeld)){
    sheet.transform.SetPositionAndRotation(rubberPlace.position,rubberPlace.rotation);
    if(sheet.TryGetComponent(out Rigidbody body)&&!body.isKinematic){body.linearVelocity=Vector3.zero;body.angularVelocity=Vector3.zero;}
    if(sheet.TryGetComponent(out WorkbenchReturn home))home.RememberHome();
   }
   sheet.gameObject.SetActive(true);
  }
  // ---- Trim step, called by the knife ----
  public bool Trim(Vector3 point,float dt){
   if(Stage!=AssemblyStage.Trim||!PaintTrim(point,dt))return false;
   if(TrimCoverage>=Ready)StartCoroutine(FinishFace());
   Refresh();return true;
  }
  bool PaintTrim(Vector3 point,float dt){bool changed=false;for(int i=0;i<trimmed.Length;i++){if(trimmed[i]>=1||Vector3.Distance(point,trimMarks[i].position)>.024f)continue;trimmed[i]=Mathf.Min(1,trimmed[i]+dt*7);if(trimmed[i]>=1){trimMarks[i].gameObject.SetActive(false);offcuts[i].SetActive(false);}changed=true;}return changed;}
  IEnumerator FinishFace(){
   Stage=AssemblyStage.Turning;Refresh();finishedFaces[Side].SetActive(true);sound.Play(1.5f);
   rubberSocket.socketActive=false;
   yield return null;
   sheets[Side].gameObject.SetActive(false);
   foreach(var mark in trimMarks)mark.gameObject.SetActive(false);
   if(Side==0){
    Quaternion start=dockPose.localRotation, end=restingDock*Quaternion.Euler(180,0,0);
    for(float t=0;t<1;t+=Time.deltaTime/.8f){dockPose.localRotation=Quaternion.Slerp(start,end,t);yield return null;}
    dockPose.localRotation=end;Side=1;
    bladeCoating.Clear();System.Array.Clear(trimmed,0,trimmed.Length);
    // The work surface follows the upward face, independently of the flipping blade.
    rubberSocket.socketActive=true;PutOnRubberPlace(sheets[1]);sheetCoatings[1].Clear();BeginGlue();
    offcuts=blackOffcuts;
   }else {
    Stage=AssemblyStage.Complete;bladeSocket.socketActive=false;yield return null;
    blade.Locked=false;
    blade.GetComponent<TableTennisRacket>().enabled=true;
    blade.GetComponent<RacketControllerGrip>().enabled=true;
    var body=blade.GetComponent<Rigidbody>();body.isKinematic=false;body.useGravity=true;
    PlayCompletionBurst();
   }
   Refresh();
  }
  void PlayCompletionBurst(){
   if(completionBurst==null||CompletionBursts>0)return;
   // Celebrate once, after both faces are trimmed and the finished racket is released.
   completionBurst.transform.SetPositionAndRotation(bladeSurface.position+Vector3.up*.012f,Quaternion.LookRotation(Vector3.up));
   completionBurst.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
   completionBurst.Play(true);CompletionBursts++;
  }
  void HideCoating(){bladeCoating.Hide();foreach(var coating in sheetCoatings)coating.Hide();foreach(var r in bladeGlue)r.gameObject.SetActive(false);foreach(var t in redGlue)t.gameObject.SetActive(false);foreach(var t in blackGlue)t.gameObject.SetActive(false);}
  // ---- The guide panel ----
  // Short and direct: one sentence that says what to do now. The glue step adds a row each for the blade and the rubber.
  void Refresh(){
   string side=Side==0?"RED SIDE":"BLACK SIDE";
   stepLabel.text=Stage==AssemblyStage.Complete?"RACKET COMPLETE":"STEP "+Mathf.Min((int)Stage+1,Steps)+" OF "+Steps+"  /  "+side;
   bool gluing=Stage==AssemblyStage.Glue;
   if(glueChecklist!=null)glueChecklist.SetActive(gluing);
   if(stepProgress!=null)stepProgress.SetActive(!gluing);
   if(gluing){shownGlueFocus=null;ShowGlueGuide();return;}
   ShowOnGlueLabels(bladeGlueLabels,GlueStep.Waiting);ShowOnGlueLabels(rubberGlueLabels,GlueStep.Waiting);
   float value=0;string progress="";
   switch(Stage){
    // The first thing read in this room: what the room is for, and which button picks things up.
    case AssemblyStage.PlaceBlade:instructionLabel.text="Build your own racket here.\nPick up "+(secondBlade!=null?"a":"the")+" BLADE (hold GRIP) and let go\nover the glowing holder.";break;
    case AssemblyStage.AttachRubber:instructionLabel.text="Pick up the "+RubberName+".\nDrop it onto the blade.";value=1;progress="Glue done";break;
    case AssemblyStage.Trim:instructionLabel.text="Pick up the KNIFE. Hold the trigger\nand cut along the gold line.";value=TrimCoverage;progress="Cut "+Mathf.RoundToInt(value*100)+"%";break;
    case AssemblyStage.Turning:instructionLabel.text=Side==0?"Red side done. Turning the blade over.":"Black side done.";value=1;break;
    case AssemblyStage.Complete:instructionLabel.text="Done! Pick up your racket.\nHold B + X together to go and play.";value=1;break;
   }
   progressLabel.text=progress;progressFill.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal,880*value);
  }
  static void ShowOnGlueLabels(GlueStatusLabel[] labels,GlueStep step){
   if(labels==null)return;
   foreach(var label in labels)if(label!=null)label.Show(step,0);
  }
 }
}