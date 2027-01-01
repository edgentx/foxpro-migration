-- SQL Server schema for the two migrated FoxPro tables.
--
-- Column names are the DBF's. Types follow what tools/loader.py reads:
--   C  nvarchar, blank stored as the empty string
--   D  date, blank stored as NULL
--   N  decimal(14,2) for money, as the FoxPro tables declare it, and int for
--      codes and counters. A bare NUMERIC is decimal(18,0) in SQL Server and
--      would round every amount to the dollar.
--
-- The DBF files are not in this repository, so the text widths are set from the
-- widths in QR86_26.PRG where it declares the same field and otherwise from the
-- longest value in data/ma.db. Check them against the DBF headers before loading
-- another extract. A value that does not fit is an error, not a truncation.
--
-- QRCAP1 is listed in program code order, so that column has a binary collation:
-- the order is then the same on every server and the same as SQLite's.
--
-- recno is the one added column: the record's position in the DBF, counted
-- from 1. FoxPro reads a table in that order and the adapters ask for it.

CREATE TABLE dbo.x86_26 (
    [recno] int NOT NULL CONSTRAINT pk_x86_26 PRIMARY KEY,
    [bfy] int NULL,
    [fy] int NULL,
    [fm] int NULL,
    [doc_code] nvarchar(4) NOT NULL,
    [docident] nvarchar(20) NOT NULL,
    [docline] int NULL,
    [docdate] date NULL,
    [structid] int NULL,
    [level0] int NULL,
    [event] nvarchar(4) NOT NULL,
    [mdnum] nvarchar(8) NOT NULL,
    [lineamt] decimal(14,2) NULL,
    [budget] decimal(14,2) NULL,
    [allot] decimal(14,2) NULL,
    [incdec] int NULL,
    [allotind] int NULL,
    [mpc] nvarchar(4) NOT NULL,
    [app_grp] nvarchar(4) NOT NULL,
    [mp] nvarchar(6) NOT NULL,
    [program] nvarchar(10) NOT NULL,
    [actnum] nvarchar(8) NOT NULL,
    [accept] date NULL,
    [start_date] date NULL,
    [end_date] date NULL
);

CREATE TABLE dbo.qrcap1 (
    [recno] int NOT NULL CONSTRAINT pk_qrcap1 PRIMARY KEY,
    [program] nvarchar(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    [deptlist] nvarchar(15) NOT NULL,
    [budget] decimal(14,2) NULL,
    [exptot] decimal(14,2) NULL,
    [expend05] decimal(14,2) NULL,
    [expend06] decimal(14,2) NULL,
    [expend07] decimal(14,2) NULL,
    [expend08] decimal(14,2) NULL,
    [expend09] decimal(14,2) NULL,
    [expend10] decimal(14,2) NULL,
    [expend11] decimal(14,2) NULL,
    [expend12] decimal(14,2) NULL,
    [expend13] decimal(14,2) NULL,
    [expend14] decimal(14,2) NULL,
    [expend15] decimal(14,2) NULL,
    [expend16] decimal(14,2) NULL,
    [expend17] decimal(14,2) NULL,
    [expend18] decimal(14,2) NULL,
    [expend19] decimal(14,2) NULL,
    [expend20] decimal(14,2) NULL,
    [expend21] decimal(14,2) NULL,
    [expend22] decimal(14,2) NULL,
    [expend23] decimal(14,2) NULL,
    [expend24] decimal(14,2) NULL,
    [expend25] decimal(14,2) NULL,
    [expend26] decimal(14,2) NULL,
    [expend27] decimal(14,2) NULL,
    [enctot] decimal(14,2) NULL,
    [enc26] decimal(14,2) NULL,
    [enc27] decimal(14,2) NULL,
    [enc28] decimal(14,2) NULL,
    [enc29] decimal(14,2) NULL,
    [enc30] decimal(14,2) NULL,
    [enc31] decimal(14,2) NULL,
    [enc32] decimal(14,2) NULL,
    [progname] nvarchar(60) NOT NULL,
    [progdesc] nvarchar(100) NOT NULL,
    [progshort] nvarchar(15) NOT NULL,
    [mp] nvarchar(6) NOT NULL,
    [mp_name] nvarchar(60) NOT NULL,
    [mpc] nvarchar(4) NOT NULL,
    [mpc_name] nvarchar(60) NOT NULL,
    [apprgrp] nvarchar(4) NOT NULL
);
