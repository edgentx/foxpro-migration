"""Load the Commonwealth's VFP tables into SQLite: the migration's first step.

DBF is a fully documented format; this reader is ~60 lines and handles the
field types the attached tables use (C, N, D). In the target architecture the
same load lands in SQL Server via SqlBulkCopy; the shape of the schema is the
deliverable here, identical either way.
"""
import sqlite3, struct, datetime, pathlib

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
                v=raw.decode('latin-1').strip() if t=='C' else raw.decode('latin-1').strip()
                if t=='N' or t=='F':
                    v=float(v) if v not in ('','.') else None
                    if v is not None and dc==0: v=int(v)
                elif t=='D':
                    v=datetime.date(int(v[:4]),int(v[4:6]),int(v[6:8])) if v and v!='        ' else None
                rec[name.lower()]=v
            recs.append(rec)
        return fields,recs

SQL_TYPE={'C':'TEXT','N':'NUMERIC','F':'NUMERIC','D':'DATE'}
def migrate(dbf, db, table):
    fields,recs=read_dbf(dbf)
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
    migrate('/tmp/foxpro/x86_26.DBF','ma.db','x86_26')
    migrate('/tmp/foxpro/qrcap1.DBF','ma.db','qrcap1')
