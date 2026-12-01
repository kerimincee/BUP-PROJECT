using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

public static class DrivingAssessmentValidation
{
    public static void Run()
    {
        var root = new GameObject("AssessmentValidation");
        try
        {
            var route = new CityDrivingRoute(); route.Points.Add(Vector3.zero); route.Points.Add(Vector3.forward * 200f); route.Distances.Add(0); route.Distances.Add(200);
            route.Events.Add(new CityDrivingRoute.Event { ScenarioId = 1, MarkedCrossing = true, Center = new Vector3(-2.25f,0,140), Forward = Vector3.forward, Distance = 140, Location = "Test crossing" });
            var driver = new GameObject("Driver"); driver.transform.SetParent(root.transform);
            var box = driver.AddComponent<BoxCollider>(); box.size = new Vector3(2,1,4);
            var rb = driver.AddComponent<Rigidbody>(); rb.isKinematic = true;
            var lights = new[] { MakeLight(root.transform, 5), MakeLight(root.transform, -5) };
            var result = new List<ObservationAssessment>();
            rb.position = new Vector3(0,0,20); Physics.SyncTransforms();
            var monitor = new DrivingRuleMonitor(route, rb, 50, result.Add, lights, null);
            Check(monitor.SignalCount == 1, "Duplicate signal heads not grouped");
            monitor.Tick(0,20,30,0); rb.position = new Vector3(0,0,60); monitor.Tick(1,60,20,0.5f);
            rb.position = new Vector3(0,0,80); monitor.Tick(2,80,0,0.5f); monitor.Tick(2.6f,80,0,0.5f);
            var stop = result.Single(x=>x.kind=="signal_stop"); Check(stop.outcome=="correct" && Mathf.Abs(stop.first_brake_distance_m-38)<0.1f && Mathf.Abs(stop.stop_distance_m-18)<0.1f,"Stop/brake distances are not from front bumper: front="+monitor.FrontExtent+", brake="+stop.first_brake_distance_m+", stop="+stop.stop_distance_m);
            foreach(var light in lights) light.State=LightState.GREEN;
            rb.position = new Vector3(0,0,100); monitor.Tick(3,100,15,0); monitor.Tick(4,101,15,0);
            Check(result.Count(x=>x.kind=="signal_pass")==1 && result.Single(x=>x.kind=="signal_pass").outcome=="correct","Green pass duplicated or failed");
            foreach(var state in new[]{LightState.RED,LightState.YELLOW,LightState.RED_AND_YELLOW})
            {
                result.Clear(); foreach(var light in lights)light.State=state;
                rb.position=new Vector3(0,0,70); monitor=new DrivingRuleMonitor(route,rb,50,result.Add,lights,null); monitor.Tick(0,70,20,0);
                rb.position=new Vector3(0,0,100); monitor.Tick(1,100,20,0);
                Check(result.Single(x=>x.kind=="signal_pass").outcome==(state==LightState.YELLOW?"info":"error"),"Signal classification wrong");
            }
            result.Clear(); lights[0].State=LightState.RED;lights[1].State=LightState.GREEN;
            rb.position=new Vector3(0,0,70); monitor=new DrivingRuleMonitor(route,rb,50,result.Add,lights,null);monitor.Tick(0,70,20,0);rb.position=new Vector3(0,0,100);monitor.Tick(1,100,20,0);
            Check(result.Single(x=>x.kind=="signal_pass").outcome=="info","Conflicting lamps falsely scored");
            result.Clear(); rb.position=new Vector3(0,0,130);monitor=new DrivingRuleMonitor(route,rb,50,result.Add,new CarTrafficLight[0],null);
            monitor.Tick(0,130,0,1);monitor.Tick(1,130,0,1);Check(result.Count==0,"Safe stop falsely overlaps crossing");
            rb.position=new Vector3(0,0,138);monitor.Tick(2,138,0,1);monitor.Tick(2.6f,138,0,1);monitor.Tick(3,138,0,1);
            Check(result.Count(x=>x.kind=="crosswalk_stop")==1,"Crosswalk obstruction missing or duplicated");
            result.Clear(); rb.position=new Vector3(0,0,10);monitor=new DrivingRuleMonitor(route,rb,50,result.Add,new CarTrafficLight[0],null);
            monitor.Tick(0,10,60,0);monitor.Tick(0.6f,10,60,0);monitor.Tick(1,10,30,0);monitor.Finish(2,30);
            Check(result.Count(x=>x.kind=="overspeed")==1 && result.Single().duration_s==1,"Continuous speed episode aggregation failed");
            var lead=new GameObject("Lead").AddComponent<Rigidbody>();lead.isKinematic=true;lead.transform.SetParent(root.transform);lead.position=new Vector3(0,0,35);
            var opposing=new GameObject("Opposing").AddComponent<Rigidbody>();opposing.isKinematic=true;opposing.transform.SetParent(root.transform);opposing.position=new Vector3(-4.5f,0,45);opposing.rotation=Quaternion.LookRotation(Vector3.back);
            result.Clear();rb.position=new Vector3(0,0,20);monitor=new DrivingRuleMonitor(route,rb,50,result.Add,new CarTrafficLight[0],new[]{lead,opposing});monitor.Tick(0,20,20,0);
            rb.position=new Vector3(-4.5f,0,21);monitor.Tick(1,21,20,0);rb.position=new Vector3(-4.5f,0,42);monitor.Tick(2,42,20,0);rb.position=new Vector3(0,0,45);monitor.Tick(3,45,20,0);
            Check(result.Single(x=>x.kind=="overtake").outcome=="error","Oncoming-risk overtake not detected");
            result.Clear();rb.position=new Vector3(0,0,20);monitor=new DrivingRuleMonitor(route,rb,50,result.Add,new CarTrafficLight[0],new[]{lead});monitor.Tick(0,20,20,0);rb.position=new Vector3(-4.5f,0,21);monitor.Tick(1,21,20,0);rb.position=new Vector3(0,0,45);monitor.Tick(2,45,20,0);
            Check(result.Single(x=>x.kind=="overtake").outcome=="info","Overtake without measured risk falsely scored as illegal");
            File.WriteAllText("driving-assessment-test.txt","PASS: green/red/yellow/red+yellow, conflicting/duplicate signal heads, front-bumper brake/stop distances, safe stop vs crosswalk obstruction, deduplication, continuous speed episode, oncoming-risk overtake and informational overtake.");
            Debug.Log("BUP DRIVING ASSESSMENT TESTS PASSED");
        }
        finally { UnityEngine.Object.DestroyImmediate(root); }
    }
    static CarTrafficLight MakeLight(Transform parent,float x)
    {
        var obj=new GameObject("Test signal");obj.transform.SetParent(parent);obj.transform.position=new Vector3(x,0,101.5f);obj.transform.rotation=Quaternion.Euler(0,90,0);
        var light=obj.AddComponent<CarTrafficLight>();light.State=LightState.RED;return light;
    }
    static void Check(bool value,string message){if(!value)throw new Exception(message);}
}
