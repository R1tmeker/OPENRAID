#!/usr/bin/env python3
"""Export localized quest-objective zone positions from tarkov.dev.

Source: https://json.tarkov.dev/regular/tasks and /regular/tasks_ru.
Coordinates describe objective zones, not necessarily item spawn points.
"""
import json, math, os, sys, urllib.request
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parent))
from fetch_data import MAP_KEYS
ROOT=Path(__file__).resolve().parent.parent

def load(name):
    req=urllib.request.Request('https://json.tarkov.dev/regular/'+name,headers={'User-Agent':'OpenRaid/1.0'})
    with urllib.request.urlopen(req,timeout=30) as r: return json.load(r)['data']

def clean(value): return ' '.join(str(value or '').replace('\t',' ').replace('\r',' ').replace('\n',' ').split())

def main():
    tasks=load('tasks')['tasks']; locale=load('tasks_ru')
    if len(tasks)<100 or len(locale)<100: raise ValueError('incomplete source')
    rows=[]; seen=set()
    for quest_id,task in tasks.items():
        for objective in task.get('objectives',[]):
            objective_id=objective.get('id',''); text=clean(locale.get(objective.get('description','')) or locale.get(objective_id))
            if not text or not objective_id: continue
            for zone in objective.get('zones',[]) or []:
                map_key=MAP_KEYS.get(zone.get('map')); pos=zone.get('position') or {}
                if not map_key: continue
                if not isinstance(pos.get('x'),(int,float)) or not isinstance(pos.get('z'),(int,float)): continue
                x,z=float(pos['x']),float(pos['z'])
                if not math.isfinite(x) or not math.isfinite(z): continue
                # Ground Zero has two map IDs for the same in-world zone.
                dedup=(quest_id,objective_id,map_key,round(x,1),round(z,1))
                if dedup in seen: continue
                seen.add(dedup)
                rows.append([quest_id,map_key,objective_id,format(x,'.3f'),format(z,'.3f'),
                             '1' if objective.get('optional') else '0',clean(objective.get('type')),text])
    if len(rows)<100: raise ValueError('too few localized objective points')
    target=ROOT/'data'/'quest_objective_points.tsv'; temp=target.with_suffix('.tsv.part')
    with temp.open('w',encoding='utf-8',newline='\n') as out:
        out.write('# tarkov.dev objective zone positions; x,z in game coordinates\n')
        for row in rows: out.write('\t'.join(row)+'\n')
    os.replace(temp,target)
    print(len(rows),'objective zone positions,',len(set(r[0] for r in rows)),'quests')
if __name__=='__main__':main()
