"""Load FoxPro DBF tables into SQLite: the migration's first step.

    python3 tools/loader.py --db ma.db X86_26.DBF QRCAP1.DBF

Each file becomes a table named after it, in lower case, replacing one that is
already there. DBF is a documented format and this reader handles the field
types the two supplied tables use (C, N, F, D) and refuses any other.

It loads SQLite only. The SQL Server schema is db/sqlserver/schema.sql; its
types are stricter than these, because SQLite's NUMERIC keeps cents and a bare
NUMERIC in SQL Server does not.
"""
import argparse, sqlite3, struct, datetime, pathlib

def read_dbf(path):
    with open(path,'rb') as f:
        hdr=f.read(32)
        nrec=struct.unpack('<I',hdr[4:8])[0]; hlen=struct.unpack('<H',hdr[8:10])[0]
        rlen=struct.unpack('<H',hdr[10:12])[0]
        n=(hlen-33)//32
        fields=[]
        for _ in range(n):
            d=f.read(32)
            if d[0:1]==b'\r': break
            name=d[0:11].split(b'\x00')[0].decode('latin-1').strip()
            fields.append((name,chr(d[11]),d[16],d[17]))
        f.seek(hlen)
        recs=[]
        for _ in range(nrec):
            r=f.read(rlen)
            if not r or r[0:1]==b'*': continue  # deleted flag
            r=r[1:]
            rec={}; pos=0
            for name,t,ln,dc in fields:
                raw=r[pos:pos+ln]; pos+=ln
                v=raw.decode('latin-1').strip()
                if t=='N' or t=='F':
                    v=float(v) if v not in ('','.') else None
                    if v is not None and dc==0: v=int(v)
                elif t=='D':
                    v=datetime.date(int(v[:4]),int(v[4:6]),int(v[6:8])).isoformat() if v and v!='        ' else None
                rec[name.lower()]=v
            recs.append(rec)
        return fields,recs

SQL_TYPE={'C':'TEXT','N':'NUMERIC','F':'NUMERIC','D':'DATE'}
def migrate(dbf, db, table):
    fields,recs=read_dbf(dbf)
    unknown=[f'{n} ({t})' for n,t,_,_ in fields if t not in SQL_TYPE]
    if unknown: raise SystemExit(f'{dbf}: unsupported field type: {", ".join(unknown)}')
    conn=sqlite3.connect(db)
    cols=', '.join(f'"{n.lower()}" {SQL_TYPE[t]}' for n,t,_,_ in fields)
    conn.execute(f'DROP TABLE IF EXISTS "{table}"')
    conn.execute(f'CREATE TABLE "{table}" ({cols})')
    names=[n.lower() for n,_,_,_ in fields]
    ph=','.join('?'*len(names))
    conn.executemany(f'INSERT INTO "{table}" VALUES ({ph})',
        (tuple(r[n] for n in names) for r in recs))
    conn.commit()
    print(f'{table}: {len(recs)} rows, {len(fields)} columns')
    return recs

if __name__=='__main__':
    ap=argparse.ArgumentParser(description='Load DBF tables into a SQLite database.')
    ap.add_argument('dbf',nargs='+',type=pathlib.Path,help='a .DBF file; the table takes its name')
    ap.add_argument('--db',required=True,help='the SQLite file to write')
    args=ap.parse_args()
    for path in args.dbf:
        migrate(path,args.db,path.stem.lower())
