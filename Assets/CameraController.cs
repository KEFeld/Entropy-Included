using UnityEngine;
using UnityEngine.EventSystems;
public class CameraController : MonoBehaviour
{
 public static bool InputBlocked;
 public float panSpeed=20,zoomSpeed=1,minZoom=2,maxZoom=110;
 private Camera view;private Vector3 dragOrigin;private bool panning;private int dragButton;
 private float targetZoom,lastZoom;
 private void Awake(){view=GetComponent<Camera>();if(view==null)view=Camera.main;if(view!=null)targetZoom=lastZoom=view.orthographicSize;}
 private void Update()
 {
  if(view==null)return;
  bool overUI=EventSystem.current!=null && EventSystem.current.IsPointerOverGameObject();
  if(!Application.isFocused || InputBlocked){panning=false;return;}
  if(Mathf.Abs(view.orthographicSize-lastZoom)>.0001f)targetZoom=view.orthographicSize;
  if(!overUI)for(int b=1;b<3;b++)if(Input.GetMouseButtonDown(b)){panning=true;dragButton=b;dragOrigin=view.ScreenToWorldPoint(Input.mousePosition);}
  if(panning && !Input.GetMouseButton(dragButton))panning=false;
  if(panning)view.transform.position+=dragOrigin-view.ScreenToWorldPoint(Input.mousePosition);
  if(!overUI)
  {
   float scroll=Input.GetAxis("Mouse ScrollWheel");if(Mathf.Abs(scroll)>.0001f)targetZoom=Mathf.Clamp(targetZoom*Mathf.Exp(-scroll*Mathf.Min(zoomSpeed,.65f)),minZoom,maxZoom);
  }
  Vector3 before=view.ScreenToWorldPoint(Input.mousePosition);
  view.orthographicSize+=(targetZoom-view.orthographicSize)*(1-Mathf.Exp(-14*Time.unscaledDeltaTime));
  if(!overUI)view.transform.position+=before-view.ScreenToWorldPoint(Input.mousePosition);
  if(!Input.GetKey(KeyCode.LeftControl) && !Input.GetKey(KeyCode.RightControl))
  {
   float x=(Input.GetKey(KeyCode.RightArrow)?1:0)-(Input.GetKey(KeyCode.LeftArrow)?1:0),y=(Input.GetKey(KeyCode.UpArrow)?1:0)-(Input.GetKey(KeyCode.DownArrow)?1:0);
   view.transform.position+=new Vector3(x,y,0)*(panSpeed*view.orthographicSize/10*Time.unscaledDeltaTime);
  }
  Vector3 position=view.transform.position;position.z=-10;view.transform.position=position;lastZoom=view.orthographicSize;
 }
 private void OnDisable(){panning=false;}
}
