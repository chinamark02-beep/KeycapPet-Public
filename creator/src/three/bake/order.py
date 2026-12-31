"""Order whole cap sprites using the actually visible surfaces at each overlap."""
import argparse
import json
from pathlib import Path
from PIL import Image
import numpy as np


def order(view, references):
    meta = json.loads((references / 'geometry.json').read_text(encoding='utf8'))
    index = json.loads((view / 'view.json').read_text(encoding='utf8'))
    color = {name: int(hex_color,16) for hex_color,name in meta['colors'].items()}
    atlas = Image.open(view / 'atlas.png').convert('RGBA')
    pixels = np.asarray(Image.open(references / 'ids.png').convert('RGB')).astype(np.int32)
    ids = (pixels[:,:,0]<<16) + (pixels[:,:,1]<<8) + pixels[:,:,2]
    # The packed source order is deterministic and suitable as a tie-break.
    # At a corner a wide key's centre may be farther away while its nearer
    # end obscures the adjacent key; the real ID pass decides that edge.
    records = index['keys']
    sprites = []
    for record in records:
        if not record['frames']:
            sprites.append(None)
            continue
        sx,sy,w,h,x,y = record['frames'][0]
        mask = np.asarray(atlas.crop((sx,sy,sx+w,sy+h)).getchannel('A')) > 224
        sprites.append((x,y,x+w,y+h,mask))
    constraints = []
    for i,a in enumerate(sprites):
        if a is None: continue
        for j in range(i+1,len(sprites)):
            b=sprites[j]
            if b is None: continue
            x,y=max(a[0],b[0]),max(a[1],b[1])
            r,t=min(a[2],b[2]),min(a[3],b[3])
            if x>=r or y>=t: continue
            overlap=(a[4][y-a[1]:t-a[1],x-a[0]:r-a[0]] &
                     b[4][y-b[1]:t-b[1],x-b[0]:r-b[0]])
            hits=ids[y:t,x:r][overlap]
            ai=int(np.count_nonzero(hits==color[records[i]['code']]))
            bj=int(np.count_nonzero(hits==color[records[j]['code']]))
            if ai!=bj:
                back,front=(j,i) if ai>bj else (i,j)
                constraints.append((abs(ai-bj),back,front))
    linked=[set() for _ in records]
    def reaches(src,dst):
        todo=[src];visited=set()
        while todo:
            s=todo.pop()
            if s==dst:return True
            if s not in visited:
                visited.add(s);todo.extend(linked[s])
        return False
    for _,back,front in sorted(constraints,reverse=True):
        if not reaches(front,back):
            linked[back].add(front)
    indices=list(range(len(records))); output=[]
    while indices:
        incoming={n for i in indices for n in linked[i]}
        ready=next(i for i in indices if i not in incoming)
        output.append(records[ready]);indices.remove(ready)
    index['keys']=output
    (view/'view.json').write_text(json.dumps(index,separators=(',',':')),encoding='utf8')


if __name__=='__main__':
    parser=argparse.ArgumentParser(description=__doc__)
    parser.add_argument('view',type=Path);parser.add_argument('references',type=Path)
    args=parser.parse_args();order(args.view,args.references)
