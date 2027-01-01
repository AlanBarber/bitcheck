# Migrating 1.x databases

New databases use XXH3-64. Existing JSON-array databases continue to use
XXHash64 for all operations until explicitly migrated. The two hashes cannot
be converted without reading the tracked files.

Normal operations print a notice to standard error for each legacy database
they open, with its path and the appropriate upgrade command. The notice does
not change the exit code or upgrade the database automatically.

Stop scheduled jobs and all other BitCheck instances, back up your databases,
and keep tracked files stable (or use a filesystem snapshot). Then run:

```bash
bitcheck --upgrade-db                 # current directory's database
bitcheck --upgrade-db --recursive     # per-directory databases
bitcheck --upgrade-db --single-db     # root database, including relative paths
```

Migration reads every tracked entry, including hidden and ignored files, and
compares its XXHash64 against the stored baseline while computing XXH3 from
the same bytes. Any missing, unreadable, changed, invalid, or unstable file
blocks the entire affected database. Investigate and manually resolve every
error before retrying; migration never updates a mismatched baseline. A
timestamp difference from the stored baseline alone does not block a
matching hash. Symlinked files and paths containing symlinked directories
are rejected. Recursive discovery skips hidden and symlinked directories;
it does not apply `.bitcheckignore` rules. Each discovered database commits
independently, and any failure makes the command return a nonzero exit code.

Before replacing a legacy database, migration creates a copy named
`.bitcheck.db.v1.bak` beside it. Each successfully upgraded database has its
own backup; a recursive run may upgrade some databases while others are
blocked. An existing backup is never overwritten: preserve or move it before
retrying. The migrated database keeps file timestamps and records the
migration verification time as its hash and last-check dates. An already
migrated database is skipped.

Keep these backups until you have verified all tracked files after the upgrade
and are confident you no longer need to roll back. For example, from the same
root directory, run the appropriate check:

```bash
bitcheck --check --recursive --strict --verbose              # per-directory databases
bitcheck --check --recursive --strict --verbose --single-db  # single root database
```

Review the output for mismatches, missing files, errors, and skipped files; a
zero exit code alone does not guarantee every file was checked. Normal
recursive checks skip hidden and ignored files and directories. Use
`bitcheck --list --recursive` (add `--single-db` for a shared database) to
review tracked entries; in per-directory mode, list any hidden directories
separately. Check skipped tracked files individually with
`bitcheck --file <path> --check --strict --verbose` (also add `--single-db`
when applicable). In per-directory mode, a filtered file may be reported as
missing even if it exists. Resolve any issues before removing the backups.

Once verification is complete and rollback is no longer needed, you can
delete the `.bitcheck.db.v1.bak` files. Do not delete the active
`.bitcheck.db` files, and continue keeping independent backups of your data
and current databases.

**Do not open a 2.0 database with BitCheck 1.x:** older versions may overwrite
it. To downgrade, stop all writers and restore the pre-migration backup.
Changes made after migration are not in that backup; preserve the new
database and reconcile those changes separately. The `.bitcheck.db.lock`
sidecar coordinates BitCheck 2.0 processes but cannot protect against 1.x or
other programs. Metadata checks cannot detect every concurrent file change.

