// Tide 8 • one layout drives both the millimetre model and the native keyboard.
import {RoundedBoxGeometry} from 'three/addons/geometries/RoundedBoxGeometry.js';
import {startPet} from './pet.js';
import layout from '../../library/keyboards/Tide8/layout.json';
import finish from '../../library/keycaps/Tide8/finish.json';

// Single-stroke artwork keeps the demo independent of installed fonts.
const legends = {
  KeyA: 'M-7 9L0 -9L7 9M-4 3H4', KeyS: 'M6 -7C1 -12 -7 -9 -6 -4S7 -1 6 5S-2 11 -7 7',
  KeyD: 'M-6 -9V9H-2C10 9 10 -9 -2 -9Z', KeyF: 'M6 -9H-6V9M-6 0H4',
  KeyZ: 'M-6 -9H6L-6 9H6', KeyX: 'M-6 -9L6 9M6 -9L-6 9',
  KeyC: 'M6 -7C-10 -18 -10 18 6 7', KeyV: 'M-7 -9L0 9L7 -9'
};

function capMaterial(T, code) {
  const {base, ink, roughness} = finish[code] ?? finish.default;
  const canvas = document.createElement('canvas');
  canvas.width = canvas.height = 256;
  const pen = canvas.getContext('2d');
  pen.fillStyle = base;
  pen.fillRect(0, 0, 256, 256);
  pen.translate(128, 128);
  pen.scale(5, 5);
  pen.strokeStyle = ink;
  pen.lineWidth = 2.8;
  pen.lineCap = pen.lineJoin = 'round';
  pen.stroke(new Path2D(legends[code]));
  const map = new T.CanvasTexture(canvas);
  map.colorSpace = T.SRGBColorSpace;
  map.anisotropy = 4;
  return new T.MeshStandardMaterial({map, roughness});
}

startPet((T, assembly) => {
  const mm = 19.05 / 100; // 100 layout units per 1u
  const width = layout.width * mm, depth = layout.height * mm;
  const box = (w, h, d, radius) => new RoundedBoxGeometry(w, h, d, 5, radius);
  function fixed(geometry, y, color, metalness, x = 0, z = 0) {
    const mesh = new T.Mesh(geometry, new T.MeshStandardMaterial({color, metalness, roughness: .38}));
    mesh.position.set(x, y, z);
    mesh.castShadow = mesh.receiveShadow = true;
    assembly.add(mesh);
  }
  fixed(box(width - .8, 3.8, depth - .8, 1.8), 1.9, 0x112539, .38);
  fixed(box(width - 2, .8, depth - 2, .35), 3.9, 0xf6a874, .6);
  fixed(box(width, 5, depth, 1.4), 6.75, 0x216582, .38);
  fixed(box(width - 7, 1, depth - 7, .5), 9, 0x112b39, .08);

  const keys = layout.keys.map(({code, x, y, w, h}) => {
    const cw = w * mm - 1, cd = h * mm - 1;
    const geometry = box(cw, 8, cd, 1.65);
    const {position, normal, uv} = geometry.attributes;
    for (let i = 0; i < position.count; i++) {
      const px = position.getX(i), py = position.getY(i), pz = position.getZ(i);
      // Narrow the top, project its print straight down, keep the skirt solid.
      position.setXYZ(i, px * (1 - .22 * (py + 4) / cw), py, pz * (1 - .22 * (py + 4) / cd));
      normal.setY(i, normal.getY(i) + .22 * (px * normal.getX(i) / cw + pz * normal.getZ(i) / cd));
      uv.setXY(i, .5 + px / cw, .5 - pz / cd);
    }
    geometry.normalizeNormals();
    const cx = (x + w / 2) * mm - width / 2, cz = (y + h / 2) * mm - depth / 2;
    fixed(box(13, 3.5, 13, .9), 11.2, 0x203746, .05, cx, cz);
    const obj = new T.Mesh(geometry, capMaterial(T, code));
    obj.name = code;
    obj.position.set(cx, 17.2, cz);
    obj.castShadow = obj.receiveShadow = true;
    assembly.add(obj);
    return {code, obj};
  });
  return {keys, travel: 3.5, pressAxis: new T.Vector3(0, 1, 0)};
});
