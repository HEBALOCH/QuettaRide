'use strict';
const zoneShapes = (() => {
    let shapes = [], center;
    const svgNode = tag => document.createElementNS('http://www.w3.org/2000/svg', tag);
    window.quettaZones = items => { shapes = items; draw(); };
    window.quettaCenterZoneMap = (lat,lng) => { [cx,cy]=project(lat,lng);z=16;draw(); };
    window.quettaEditZones = (items, origin, recenter) => {
        shapes = items; center = origin;
        if (recenter) fit(); else draw();
    };
    return {
        fitPoints() {
            const pts = shapes.find(s => s.draft)?.points;
            return pts?.length ? pts : center ? [center] : [];
        },
        draw(size, left, top, project) {
            const nodes = [];
            for (const s of shapes) {
                if (!s.points.length) continue;
                const xy = s.points.map(p => {
                    const [x,y] = project(p.lat,p.lng);
                    return [x*size-left,y*size-top];
                });
                const road = s.kind === 'Road', color = s.kind === 'Territory' ? '#087357' : '#b3152a';
                const geom = svgNode(road ? 'polyline' : 'polygon');
                geom.setAttribute('points',xy.map(pair=>pair.join(',')).join(' '));
                geom.setAttribute('fill',road?'none':color);
                geom.setAttribute('fill-opacity','.19');
                geom.setAttribute('stroke',color);
                geom.setAttribute('stroke-opacity',road?'.67':'.95');
                const metresPerPixel=40030230*Math.cos(s.points[0].lat*Math.PI/180)/size;
                geom.setAttribute('stroke-width',road?Math.max(3,2*s.radius/metresPerPixel):2.5);
                geom.setAttribute('stroke-linecap','round');geom.setAttribute('stroke-linejoin','round');
                nodes.push(geom);
                if(s.draft) for(const [i,[x,y]] of xy.entries()) {
                    const dot=svgNode('circle');dot.setAttribute('cx',x);dot.setAttribute('cy',y);
                    dot.setAttribute('r',9);dot.setAttribute('fill','white');dot.setAttribute('stroke',color);
                    dot.setAttribute('stroke-width',2);nodes.push(dot);
                    const number=svgNode('text');number.setAttribute('x',x);number.setAttribute('y',y+3.5);
                    number.setAttribute('text-anchor','middle');number.setAttribute('font-size','10');
                    number.setAttribute('fill','#202e28');number.textContent=String(i+1);nodes.push(number);
                }
            }
            document.querySelector('#boundaries').replaceChildren(...nodes);
        }
    };
})();
