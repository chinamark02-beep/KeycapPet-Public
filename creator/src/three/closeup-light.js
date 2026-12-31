// The light seen in the metal is also the light that illuminates the plastic.
// PMREM prefilters this HDR set for both diffuse and specular reflection.
export function createCloseupEnvironment(THREE, renderer) {
  const room = new THREE.Scene();
  const dome = new THREE.SphereGeometry(12, 48, 24);
  const material = new THREE.ShaderMaterial({
    side: THREE.BackSide,
    toneMapped: false,
    vertexShader: `
      varying vec3 direction;
      void main() {
        direction = position;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position, 1.0);
      }`,
    fragmentShader: `
      varying vec3 direction;
      // Project a viewing ray onto a finite flat card. Size is the ratio of
      // half extent to distance. Feathering models the falloff within a scrim.
      float card(vec3 ray, vec3 centre, vec2 size, float feather, float graded) {
        vec3 n = normalize(centre);
        float front = dot(ray, n);
        if (front <= 0.001) return 0.0;
        vec3 u = normalize(vec3(1.,0.,0.) - n.x*n);
        vec3 v = cross(n, u);
        vec2 p = vec2(dot(ray,u), dot(ray,v)) / (front * size);
        vec2 edge = 1.0 - smoothstep(vec2(1.0-feather), vec2(1.0), abs(p));
        float gradient = mix(1.0, mix(0.12,1.0,smoothstep(-0.95,0.80,p.y)), graded);
        return edge.x * edge.y * gradient;
      }
      void main() {
        vec3 d = normalize(direction);
        vec3 room = vec3(mix(0.15, 0.32, 0.5+0.5*d.y));
        // Main scrim above and to camera-left. The strip behind it is feathered
        // across the sheet to give the metal a broad dark-to-light transition.
        vec3 light = room + vec3(1.00,0.98,0.955)*8.4 *
          card(d, vec3(-0.63,1.00,-0.29), vec2(1.75,1.06), 0.42, 1.0);
        // Long rear kicker defines the chamfer; both reflectors are weaker.
        light += vec3(0.98,0.99,1.0)*3.4 *
          card(d, vec3(0.43,0.34,-1.0), vec2(1.17,0.24), 0.55, 0.70);
        light += vec3(1.0,0.99,0.975)*1.40 *
          card(d, vec3(0.18,0.24,1.00), vec2(1.50,0.87), 0.58, 0.4);
        light += vec3(1.0,0.99,0.97)*2.65 *
          card(d, vec3(0.04,-1.0,-0.08), vec2(1.40,0.98), 0.50, 0.35);
        // A black flag just off to the right creates a dark line of separation.
        light *= 1.0-0.79*card(d, vec3(0.93,0.10,0.45), vec2(0.30,1.05), 0.32, 0.);
        gl_FragColor = vec4(light, 1.0);
      }`,
  });
  room.add(new THREE.Mesh(dome, material));
  const pmrem = new THREE.PMREMGenerator(renderer);
  const result = pmrem.fromScene(room, 0.012, 0.1, 40);
  dome.dispose();
  material.dispose();
  pmrem.dispose();
  return result;
}
