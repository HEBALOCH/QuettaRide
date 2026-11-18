namespace QuettaRide;

internal static class MapPage
{
    public static IResult Render(IConfiguration config, IWebHostEnvironment environment)
    {
        var key = config["Maps:BrowserKey"];
        if (string.IsNullOrWhiteSpace(key))
            return Results.File(Path.Combine(environment.WebRootPath, "street-map.html"), "text/html; charset=utf-8");
        var url = "https://maps.googleapis.com/maps/api/js?loading=async&amp;callback=initMap&amp;key=" + Uri.EscapeDataString(key);
        return Results.Content($$$"""
            <!doctype html><html><head><meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <style>html,body,#map{height:100%;margin:0}p{font:16px sans-serif;padding:1rem}#lineKey{position:absolute;bottom:24px;left:8px;background:#fffffff2;color:#284b3c;border-radius:7px;padding:4px 7px;font:12px system-ui}#lineKey:before{content:"";display:inline-block;vertical-align:middle;width:15px;border-top:2px dashed #34745b;margin-inline-end:4px}</style>
            <script src="/map-motion.js"></script></head>
            <body><div id="map"><p>Loading mapâ€¦</p></div><script>
            function initMap(){
              const args=new URLSearchParams(location.hash.slice(1));
              const point=mapMotion.point;
              const pickup=point('pick'),drop=point('drop'),rider=point('rider');
              const ur=args.get('lang')==='ur';
              const map=new google.maps.Map(document.getElementById('map'),{
                center:pickup||drop||{lat:30.194,lng:67.009},zoom:14,disableDefaultUI:true,zoomControl:true,gestureHandling:'greedy'
              });
              let overlays=[];
              window.quettaZones=items=>{
                for(const o of overlays)o.overlay.setMap(null);
                overlays=items.map(s=>{
                  const opts={map,clickable:false,strokeColor:'#b3152a',strokeOpacity:.75};
                  const road=s.kind==='Road';
                  const overlay=road?new google.maps.Polyline({...opts,path:s.points}):new google.maps.Polygon({...opts,paths:s.points,strokeWeight:2,fillColor:'#b3152a',fillOpacity:.2});
                  return {overlay,road,shape:s};
                });
                widths();
              };
              function widths(){for(const o of overlays)if(o.road)o.overlay.setOptions({strokeWeight:Math.max(3,2*o.shape.radius*256*2**map.getZoom()/(40030230*Math.cos(o.shape.points[0].lat*Math.PI/180)))});}
              map.addListener('zoom_changed',widths);
              window.dispatchEvent(new Event('map-zones-ready'));
              const bounds=new google.maps.LatLngBounds();
              for(const [position,label] of [[pickup,'A'],[drop,'B']]){
                if(position){new google.maps.Marker({map,position,label,animation:mapMotion.entrance&&mapMotion.enabled()?google.maps.Animation.DROP:null});bounds.extend(position);}
              }
              if(rider){
                const stale=args.has('stale');
                const marker=new google.maps.Marker({map,position:rider,clickable:false,
                  title:stale?(ur?'آخری معلوم مقام':'Last rider position'):(ur?'رائیڈر':'Rider'),
                  icon:{path:google.maps.SymbolPath.CIRCLE,scale:9,fillColor:stale?'#68746b':'#265f80',fillOpacity:1,strokeColor:'#fff',strokeWeight:3}});
                bounds.extend(rider);
                mapMotion.rider(rider,p=>marker.setPosition(p));
              }
              if(pickup&&drop&&(pickup.lat!==drop.lat||pickup.lng!==drop.lng)){
                const dash={path:'M 0,-1 0,1',strokeOpacity:1,strokeWeight:2,scale:2};
                const line=new google.maps.Polyline({map,clickable:false,path:[pickup,drop],strokeColor:'#35755e',strokeOpacity:0,
                  icons:[{icon:dash,offset:'0',repeat:'12px'}]});
                if(mapMotion.entrance)mapMotion.tween(440,p=>line.set('icons',[{icon:{...dash,strokeOpacity:p},offset:'0',repeat:'12px'}]));
                const key=document.createElement('span');key.id='lineKey';key.textContent=ur?'براہ راست فاصلہ':'Direct line';document.body.append(key);
              }
              let hasZone=false;
              for(const cell of args.getAll('zone').slice(0,100)){
                const [lat,lng,count]=cell.split(',').map(Number);
                if(!Number.isFinite(lat)||Math.abs(lat)>90||!Number.isFinite(lng)||Math.abs(lng)>180||!Number.isInteger(count)||count<1)continue;
                const position={lat,lng};
                new google.maps.Marker({map,position,clickable:false,label:{text:String(count),color:'#ffffff'},
                  icon:{path:google.maps.SymbolPath.CIRCLE,scale:13,fillColor:'#00695c',fillOpacity:1,strokeColor:'#ffffff',strokeWeight:2} });
                hasZone=true;bounds.extend(position);
              }
              if((pickup&&drop)||rider||hasZone)map.fitBounds(bounds,36);
              if(args.get('select')==='1'){
                const chosen=point('chosen');
                const pin=new google.maps.Marker({map,position:chosen||undefined,visible:!!chosen});
                if(chosen){bounds.extend(chosen);map.fitBounds(bounds,36);}
                window.quettaSetSelected=(lat,lng,recenter=false)=>{
                  if(!mapMotion.valid(lat,lng))return;
                  pin.setPosition({lat,lng});pin.setVisible(true);
                  if(recenter&&!map.getBounds()?.contains({lat,lng})){
                    if(mapMotion.enabled())map.panTo({lat,lng});else map.setCenter({lat,lng});
                  }
                  if(mapMotion.enabled()){pin.setAnimation(null);pin.setAnimation(google.maps.Animation.DROP);}
                };
                map.addListener('click',e=>{
                  window.quettaSetSelected(e.latLng.lat(),e.latLng.lng());
                  location.href='quettaride://pin?lat='+e.latLng.lat()+'&lng='+e.latLng.lng();
                });
              }
            }
            </script><script src="/map-restrictions.js"></script><script async src="{{{url}}}"></script></body></html>
            """, "text/html; charset=utf-8");
    }
}
