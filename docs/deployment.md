# Deploying the app

A step-by-step guide for Burak. You do every server, DNS and account step
yourself; nothing here goes into the repository. Wherever you see
`example.com`, use your own domain: it lives only in the server's settings.

What you end up with: one small server in Finland (Hetzner, Helsinki) running two Docker
containers. **Caddy** answers on `https://rooms.<your domain>`, fetches the
HTTPS certificate by itself and passes `/api` to the **API**. The database is
a file on the server's disk. The images are built and published by CI (see
[integrations.md](integrations.md)).

**Until Burak has finished Milestone 2a's release gate, this server holds test
participants and invented data only.** The notice, the retention rules and the
hourly consistent database copy are in the app; what is left is yours to do by
hand (Hetzner Backups, one restore test, the Hetzner agreement, the settings
below). See step 9.

## 1. Hetzner: the server

1. Create a Hetzner Cloud account and a **project**.
2. Add your **SSH public key** to the project (Security, SSH keys). On
   Windows, `ssh-keygen -t ed25519` makes one; add the contents of the
   `.pub` file, never the private one.
3. Create a **firewall** (Firewalls) with inbound rules for only: TCP 22
   (SSH), TCP 80, TCP 443 and ICMP. Nothing else. Apply it to the server.
4. Create the server: location **Helsinki** (Finland, EU; what we use. The
   German locations cost a little more), image **Ubuntu 26.04 LTS** (24.04
   also works), type: the smallest **shared x86** plan with at least 2 GB of
   memory (redrawing a very large photo briefly needs about 160 MB); in
   December 2026 that was **CPX12** (Regular Performance, 1 AMD vCPU, 2 GB).
   Check availability and the price when you buy. Choose the SSH key and the
   firewall. Give it a **public IPv4** address. IPv6 may stay on, but we do
   not use it (see [IPv6](#ipv6)).
5. Note the server's IPv4 address.

## 2. The server: basic safety

Connect: `ssh root@<server IPv4>` (this is the last time you use root).

1. Update and turn on automatic security updates (answer **Yes** if asked
   about automatic updates; if a reboot is needed, `reboot` and connect again):
   ```
   apt update && apt upgrade -y
   apt install -y unattended-upgrades
   dpkg-reconfigure -plow unattended-upgrades
   ```
2. Make your own user with sudo and your key (replace `burak`):
   ```
   adduser burak
   usermod -aG sudo burak
   mkdir -p /home/burak/.ssh
   cp /root/.ssh/authorized_keys /home/burak/.ssh/
   chown -R burak:burak /home/burak/.ssh
   chmod 700 /home/burak/.ssh && chmod 600 /home/burak/.ssh/authorized_keys
   ```
3. **Keep this window open.** In a second window check that
   `ssh burak@<server IPv4>` works and `sudo whoami` prints `root`.
4. Switch off passwords and root login (as `burak`):
   ```
   printf 'PasswordAuthentication no\nPermitRootLogin no\n' | sudo tee /etc/ssh/sshd_config.d/10-hardening.conf
   sudo systemctl restart ssh
   ```
   Check from a third window that a new `ssh burak@...` still works before
   closing the others.
5. Install **Docker Engine and the Compose plugin** by following Docker's
   official steps for Ubuntu (use the "apt repository" method; 26.04 is
   supported): <https://docs.docker.com/engine/install/ubuntu/>. Then let your user run
   Docker, and log out and in again:
   ```
   sudo usermod -aG docker burak
   ```
   (Being in the `docker` group is as powerful as root. That is acceptable on
   a server only you use.) Check: `docker compose version`.

## 3. DNS: the address

At the place that hosts your domain's DNS, add one record:

| Type | Name | Value |
|---|---|---|
| A | `rooms` | the server's IPv4 address |

Do **not** add an AAAA record (see [IPv6](#ipv6)). Most DNS hosts want only
`rooms` in the name field and add the domain themselves. If your DNS host
offers a proxy (Cloudflare's orange cloud), set the record to **DNS only**:
otherwise Caddy cannot get its certificate and the app sees the proxy's
address instead of the visitor's. Check later with
`nslookup rooms.<your domain>`.

## 4. Resend: sending sign-in emails

1. Create an account at <https://resend.com>.
2. **Domains, Add domain**: enter `rooms.<your domain>` and choose the region
   **Ireland (eu-west-1)**. The region only decides where emails are sent from;
   see step 6.
3. Resend shows the DNS records to add. Add **exactly** what it shows, by hand
   at your DNS host, copying each value with Resend's copy button (the screen
   shortens them). In December 2026 that was a **DKIM** TXT record at
   `resend._domainkey.rooms` and, for sending, two **CNAME** records at
   `rsend.rooms` and `send.rooms` (older guides show an MX and an SPF TXT record
   instead). Leave "Enable receiving" off. Prefer this to Resend's "Auto
   configure", which asks for permission to change your domain's DNS. Never
   change the main domain's own mail records. Wait until Resend says the domain
   is **Verified**.
4. Add a **DMARC** record: TXT, name `_dmarc.rooms`, value
   `v=DMARC1; p=none; rua=mailto:<an address you read>;`. `p=none` blocks
   nothing; `rua` asks mail providers to send you daily summary reports about
   who sends mail as this domain, so you can see problems before tightening the
   policy later (`p=quarantine`). The reports are XML files and arrive in that
   inbox; use an address you actually read. Resend suggests `_dmarc` on the main
   domain instead; that applies to all of the domain's mail, so prefer
   `_dmarc.rooms` unless you mean to set a policy for the whole domain. (Our
   first deployment ended up with `v=DMARC1; p=none;` on the main domain, which
   blocks nothing and covers `rooms` too.)
5. **API Keys, Create**: permission **Sending access**, domain
   `rooms.<your domain>`. Copy the key once; you paste it in step 6. Do not
   store it anywhere else.
6. For the privacy notice: the free plan allows 100 emails a day, 3,000 a
   month and 3 domains, and keeps data for 30 days (checked 2026-12-02). The
   region only decides where emails are sent from: Resend stores all account
   data, including email metadata and logs, in the US. Details and sources in
   [integrations.md](integrations.md#resend).

## 5. GitHub: make the images public, once

CI builds and tests both images on every pull request. When a change is merged
to `main`, a separate job (**Publish images**) publishes the tested images to
GitHub's container registry, tagged with the full commit SHA. After the **first** publish:

1. GitHub, your profile, **Packages**: open `idea-discovery-app/api`, then
   **Package settings**, **Change visibility**, **Public**.
2. Do the same for `idea-discovery-app/web`.

The images hold only the app's code, no settings or data, and being public
lets the server download them without a password. Do this once; later images
inherit it.

## 6. The server: settings

1. Copy the `deploy` folder to the server from the same commit as the images.
   On your computer, from the repository folder:
   ```
   scp -r deploy burak@<server IPv4>:~/idea-discovery
   ```
2. On the server:
   ```
   cd ~/idea-discovery
   chmod +x *.sh
   sudo install -d -o 1654 -g 1654 -m 700 /srv/idea-discovery/data
   cp .env.example .env
   chmod 600 .env
   openssl rand -base64 48
   ```
   The last command prints a random key. Copy it.
3. Edit `.env` (`nano .env`) and fill in:
   - `IMAGE_TAG`: the full commit SHA of a build published from `main` (the
     repository's Actions page, or the Packages page).
   - `APP_DOMAIN` and `App__PublicBaseUrl`: `rooms.<your domain>`, and the same
     as `https://rooms.<your domain>`.
   - `Consultant__Email`: your email address, the one you sign in with.
   - `Auth__TokenKey`: the key you generated.
   - `Email__From`: for example `Rooms <noreply@rooms.<your domain>>`.
   - `Email__Resend__ApiKey`: the Resend key from step 4.
   - `Privacy__ControllerName`: the name the privacy notice shows as the person
     responsible for people's data (your name, or your company's).
   - `Privacy__ContactEmail`: the address people can write to about their data
     (to ask for a copy, a correction or a deletion). Use one you read.

   **Set both `Privacy__` settings before you update to the build that has the
   privacy notice.** Without them the API refuses to start and names the missing
   setting in its log (`docker compose logs --tail 40 api`). `update.sh` stops the
   old API before the new one starts, so the app would be down until you add them
   to `.env` and run `docker compose up -d`. They are never in the repository,
   which is public.

   Leave `Proxy__KnownProxy`, `DATA_DIR` and `Email__Provider` as they are.
   The file is private to you (`chmod 600`); never copy it elsewhere or paste
   it into a chat or an issue.

## 7. First start

```
cd ~/idea-discovery
docker compose up -d
docker compose ps
```

The first start downloads the images and Caddy fetches the certificate; give it
a minute. Then:

1. Open `https://rooms.<your domain>/api/health`. It should show
   `{"status":"ok"}`. (That the API answers proves its settings are valid and
   the image library works.)
2. Open `https://rooms.<your domain>`, sign in with your `Consultant__Email`
   and request a link. The email arrives from Resend; the link signs you in.
   Each link works once. Afterwards, open the address itself (a bookmark
   helps): a browser stays signed in for 30 days. One address gets at most
   three links an hour; past that, requests are dropped without a sign (so the
   page never reveals who has an account). Copy a link on the People screen
   instead.

If something is wrong, see the logs (step 8). If the certificate does not
arrive, check that the DNS record points at the server and that ports 80 and
443 are open in the Hetzner firewall.

## 8. Day to day

**Update** to a new build (use a commit whose **Publish images** job in GitHub Actions is green; a quick
merge after another can cancel the earlier run, so that commit was never
published, and `update.sh` then stops safely at the download):

```
cd ~/idea-discovery
./update.sh <full-commit-sha>
```

It downloads the new images, stops the API, copies the database to
`/srv/idea-discovery/data/backups/pre-update-<new-sha>-from-<previous-sha>-<time>.db`, keeps only the
newest two copies (it only looks at `pre-update-*.db`, so
`latest-consistent.db` is never touched), starts the new build and waits until
it is healthy. The app itself deletes a pre-update copy 30 days after it was made. It
prints the **previous tag**; keep it for a rollback. Database changes in the
new build are applied on start and cannot be undone, which is why rollback
restores the copy.

**Roll back** if an update goes wrong:

```
./rollback.sh <previous-sha>
```

A rollback is a security event, so the script does more than go back. It
restores the database copy that `update.sh` made when it installed the build
you are rolling back from, and only if its name says it was taken before the
update from the SHA you give (it refuses otherwise, naming what it expects), so it only works for
the most recent update. **A rollback is no longer possible once the pre-update
copy is older than 30 days**: the app has deleted it by then. What was done after
the copy is lost; the replaced database is kept aside as `rolled-back-<time>.db`
(the newest two are kept, and the app deletes each after 30 days). Then:

- **Every unused sign-in link stops working.** Links are stored only as a
  keyed hash, under `Auth__TokenKey`; the script writes a new key, so no old
  link matches.
- **Everyone is signed out.** The script deletes the Data Protection keys
  folder. Session cookies and the antiforgery token are protected with those
  keys, so every cookie in every browser becomes unreadable. Sessions made
  after the copy are also gone with the restored database.

- **Access you removed after the copy comes back.** Removed members are
  members again, revoked invitations are open again and rejected join requests
  are pending again.

**Before telling anyone to sign in again**, re-apply those removals,
revocations and rejections. The replaced database lists them in its audit log.
To read it, install the SQLite tool once (`sudo apt install -y sqlite3`), then:

```
sudo sqlite3 -readonly /srv/idea-discovery/data/backups/rolled-back-<time>.db   "SELECT CreatedAt, Action, Details FROM AuditEvents
   WHERE Action IN ('member_removed','invitation_revoked','join_rejected')
   ORDER BY CreatedAt;"
```

Look at the entries dated after the time in the name of the copy that was
restored (`pre-update-<new-sha>-from-<previous-sha>-<time>.db`). `Details` names the person (for a
removed member, as `user:<id>`; to find the email, run
`SELECT Id, Email FROM Users;` the same way). Then sign in yourself, repeat
each removal, revocation or rejection in the app, and only then ask people to
request a new link (you can copy one from the People screen). The scripts never
print secrets.

**Where things are**

- Data, on the server: `/srv/idea-discovery/data` (owner uid 1654, mode 700,
  so use `sudo` to look): `idea-discovery.db` (the database), `keys/` (Data
  Protection keys), `backups/` (`latest-consistent.db`, a consistent copy the app
  makes every hour; the newest two pre-update copies and the newest two
  rolled-back databases, each deleted after 30 days).
- Certificates: a Docker volume, kept by Docker.
- Settings: `~/idea-discovery/.env`.

**What the app does by itself.** A minute after it starts, and then every hour,
the API writes a consistent copy of the database to `backups/latest-consistent.db`
(log line "Made a consistent copy of the database"). Once a day (and at start)
it blanks the browser or device and IP address on sign-in records, audit entries
and join requests that are more than 30 days old, and deletes `pre-update-*.db`
and `rolled-back-*.db` copies (with their `-wal` files) last written more than 30
days ago. It touches nothing else: no messages, names or times, and no other file.
A failure is logged as a warning and never stops the app.

**Logs** (from `~/idea-discovery`): `docker compose logs --tail 100 api`, and
`docker compose logs --tail 100 web` for Caddy. Add `-f` to follow them live.
Docker keeps the last 30 MB per service. There is no log shipping.

**Stop or start:** `docker compose stop` and `docker compose up -d`. The
containers also restart by themselves after a server reboot.

## IPv6

We use IPv4 only for now, so `rooms.<domain>` has an A record and no AAAA
record, and compose publishes ports 80 and 443 on `0.0.0.0` only. Reason: with
Docker's default network, a visitor arriving over IPv6 reaches Caddy through
Docker's own proxy, so the app would see Docker's address instead of the
visitor's, and every IPv6 visitor would share one rate-limit bucket. IPv4
visitors keep their real address.

To use IPv6 later, enable IPv6 on the compose network (and Docker's IPv6
firewall support), publish on `[::]` too, add the AAAA record, and then check
(in the 9c deployment check) that a request from an IPv6 address appears in
the API's audit entries with that address, not a Docker one.

## Backups and restore

Two kinds of copy exist, for two different failures:

- **Hetzner Backups** copy the whole server disk once a day. They are the
  protection against losing the server or the disk.
- **`backups/latest-consistent.db`** is a copy of the database that the app
  writes every hour. Hetzner copies a server while it runs, and the copy of a
  database that is being written is not guaranteed to be consistent. This file is
  written by SQLite in one piece (`VACUUM INTO`, then renamed into place), so every
  Hetzner backup holds a database copy that opens and passes SQLite's own check,
  at most an hour old. The file is owned by the app user (uid 1654) like the rest
  of the data folder and is replaced, never edited.

### Switch on Hetzner Backups (once)

1. Hetzner Cloud Console, your project, the server, **Backups**, **Enable
   backups**. They are daily and seven are kept (the oldest is replaced by the
   newest). Hetzner chooses the time of day. The backups are stored in the same
   location as the server (Helsinki, Finland) and are deleted when the server is
   deleted. They cost a fraction of the server's price; the Console shows it.
2. Conclude Hetzner's data-processing agreement, as the account owner, at
   <https://accounts.hetzner.com/account/dpa>. Keep the confirmation.

Deleting a person's data from the app leaves it in Hetzner's backups for up to 7
days and in pre-update copies for up to 30 days (see "Handling a privacy
request"). The privacy notice says so.

### Test a restore (once, then after big changes)

Do this on a **temporary** server made from a backup, never on the real one. It
proves the backup exists, the database in it opens and the app starts from it.
No DNS is changed, Caddy does not start (so no certificate is requested) and no
email can be sent.

1. In the Console, the real server, **Backups**: open the menu (the three dots) of
   the newest backup and choose **Create new Server**. Location Helsinki, any
   small type, the same SSH key. For the firewall, make a new one called
   `restore-test` that allows only TCP 22 inbound, and apply it, so nothing on the
   copy can be reached from the internet. Note the new server's IPv4 address.
   **The copy holds the real data and your `.env` secrets. Delete it in step 6.**
2. Connect: `ssh burak@<new server IPv4>`. Docker may have started the containers
   by itself, because the copy was running when it was backed up. Stop everything:
   ```
   cd ~/idea-discovery
   docker compose stop
   ```
3. Look at the files and check both databases, read-only. (`sudo apt install -y
   sqlite3` first if `sqlite3` is missing.)
   ```
   sudo ls -l /srv/idea-discovery/data /srv/idea-discovery/data/backups
   for f in idea-discovery.db backups/latest-consistent.db; do
     echo "== $f"
     sudo sqlite3 -readonly "/srv/idea-discovery/data/$f" \
       "PRAGMA integrity_check; SELECT COUNT(*) AS users FROM Users; SELECT COUNT(*) AS messages FROM Messages; SELECT MAX(CreatedAt) AS newest_message FROM Messages;"
   done
   ```
   `latest-consistent.db` must print `ok`, and the counts and the newest message
   must be what you expect (at most an hour older than the backup). The live
   `idea-discovery.db` should print `ok` too, but a file copied while the app was
   writing may not; that is exactly why the consistent copy exists. If only the
   consistent copy passes, the backup is good: restore from that file (below).
4. Start only the API, and check its health from inside the server:
   ```
   docker compose up -d --no-deps api
   sleep 30
   docker inspect -f '{{.State.Health.Status}}' "$(docker compose ps -q api)"
   docker compose logs --tail 20 api
   ```
   The first line should print `healthy`. If the API refuses to start, the log
   names the setting (for example the two `Privacy__` ones).
5. Optional, and worth doing once: test the real restore step on this copy. Follow
   "Restore only the database" below, then run step 4 again.
6. **Delete the temporary server**: Console, the new server, **Delete**. Delete
   the `restore-test` firewall too if you will not use it again. Write down the
   date of the test and what you saw.

### Restore for real

Everything since the backup is lost, and what you removed since may come back
(removed members, revoked invitations, rejected join requests): read the second
half of "Roll back" above before telling anyone to sign in again.

**Lost or broken server.** In the Console, the server, **Backups**, the menu of the
backup you want, **Rebuild** (the server keeps its address; the disk is replaced
by the backup). Then `cd ~/idea-discovery && docker compose ps`; if the API is
not running, `docker compose up -d`. If the database in the backup looks damaged
(step 3 above), use "Restore only the database".

**Restore only the database** (the server is fine, the data is wrong). With the API
stopped, so nothing writes while you copy:
```
cd ~/idea-discovery
docker compose stop api
data=/srv/idea-discovery/data
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
sudo mv "$data/idea-discovery.db" "$data/backups/rolled-back-$stamp.db"
if sudo test -f "$data/idea-discovery.db-wal"; then sudo mv "$data/idea-discovery.db-wal" "$data/backups/rolled-back-$stamp.db-wal"; fi
sudo rm -f "$data/idea-discovery.db-shm"
sudo cp "$data/backups/latest-consistent.db" "$data/idea-discovery.db"
sudo chown 1654:1654 "$data/idea-discovery.db"
sudo chmod 600 "$data/idea-discovery.db"
docker compose up -d
```
The replaced database is kept as `rolled-back-<time>.db` (the app deletes it after
30 days). Check the health as in step 4 above, and sign in.

## Handling a privacy request

Until the app can delete data itself (M4), Burak does it by hand on the server.
Both tasks below were written against this schema (every foreign key is
`RESTRICT` except the project image, which cascades) and tried on a copy of a
development database; the database refuses a delete that would leave something
pointing at nothing, and then nothing is changed. Do the work on the real server
only after reading it through.

The person asks the address in `Privacy__ContactEmail`. Check who they are before
you give or delete anything (write back to the address you invited, not to one in
their message).

### Give someone a copy of their data

With the API running, read-only. Put the person's email address, in lower case, in
`PERSON_EMAIL`:
```
PERSON_EMAIL='someone@example.com'
sudo sqlite3 -readonly -json /srv/idea-discovery/data/idea-discovery.db <<SQL > ~/their-data.json
SELECT 'account' AS what, Id, Email, DisplayName, UiLanguage, CreatedAt FROM Users WHERE Email = '$PERSON_EMAIL';
SELECT 'project' AS what, p.TitleEn AS Project, pm.Role, pm.JoinedAt FROM ProjectMembers pm
  JOIN Projects p ON p.Id = pm.ProjectId JOIN Users u ON u.Id = pm.UserId WHERE u.Email = '$PERSON_EMAIL';
SELECT 'message' AS what, p.TitleEn AS Project, c.Number AS Conversation, m.Sequence, m.CreatedAt, m.Language, m.Text FROM Messages m
  JOIN Conversations c ON c.Id = m.ConversationId JOIN Projects p ON p.Id = c.ProjectId
  JOIN Users u ON u.Id = m.AuthorId WHERE u.Email = '$PERSON_EMAIL' ORDER BY m.CreatedAt;
SELECT 'translation' AS what, t.Language, t.Text, t.CreatedAt FROM MessageTranslations t
  JOIN Messages m ON m.Id = t.MessageId JOIN Users u ON u.Id = m.AuthorId WHERE u.Email = '$PERSON_EMAIL';
SELECT 'invitation' AS what, Email, DisplayName, Language, CreatedAt, ExpiresAt, RevokedAt, AcceptedAt FROM Invitations WHERE Email = '$PERSON_EMAIL';
SELECT 'join request' AS what, Name, UncheckedEmail, State, CreatedAt, Device, IpAddress FROM JoinRequests
  WHERE UncheckedEmail = '$PERSON_EMAIL' OR UserId IN (SELECT Id FROM Users WHERE Email = '$PERSON_EMAIL');
SELECT 'sign-in' AS what, s.CreatedAt, s.ExpiresAt, s.RevokedAt, s.LastSeenAt, s.Device, s.IpAddress FROM UserSessions s
  JOIN Users u ON u.Id = s.UserId WHERE u.Email = '$PERSON_EMAIL';
SELECT 'log' AS what, a.CreatedAt, a.Action, a.Details, a.IpAddress FROM AuditEvents a
  JOIN Users u ON u.Id = a.ActorUserId WHERE u.Email = '$PERSON_EMAIL' ORDER BY a.CreatedAt;
SQL
```
The file holds one list per kind of data (empty ones are left out). Read it before you send it; times are UTC. Sign-in links are stored only as
hashes, so there is nothing to give from them. Messages from other people in the
same conversation are not this person's data and are not included. Send the file
to the person's own address, then delete it (`rm ~/their-data.json`).

### Delete a project with everything in it

1. Find the project's id: `sudo sqlite3 -readonly /srv/idea-discovery/data/idea-discovery.db "SELECT Id, TitleEn, CreatedAt FROM Projects;"`
2. Stop the API, so nothing writes, and take a copy to go back to:
   ```
   cd ~/idea-discovery
   docker compose stop api
   data=/srv/idea-discovery/data
   sudo sqlite3 "$data/idea-discovery.db" ".backup '$data/backups/before-deletion-$(date -u +%Y%m%dT%H%M%SZ).db'"
   ```
3. Delete, all in one transaction. With `.bail on`, any error stops the script and
   the transaction is rolled back when `sqlite3` exits, so nothing is half done.
   The first check stops it unless exactly one project matches the id.
   ```
   PROJECT_ID='paste-the-id-here'
   sudo sqlite3 "$data/idea-discovery.db" <<SQL
   .bail on
   PRAGMA foreign_keys = ON;
   BEGIN IMMEDIATE;
   CREATE TEMP TABLE target (Id TEXT);
   INSERT INTO target SELECT Id FROM Projects WHERE Id = '$PROJECT_ID' COLLATE NOCASE;
   CREATE TEMP TABLE one_project (n INTEGER CHECK (n = 1));
   INSERT INTO one_project SELECT COUNT(*) FROM target;
   DELETE FROM MessageTranslations WHERE MessageId IN
     (SELECT m.Id FROM Messages m JOIN Conversations c ON c.Id = m.ConversationId WHERE c.ProjectId IN (SELECT Id FROM target));
   DELETE FROM Messages WHERE ConversationId IN (SELECT Id FROM Conversations WHERE ProjectId IN (SELECT Id FROM target));
   DELETE FROM Conversations WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM SignInTokens WHERE InvitationId IN (SELECT Id FROM Invitations WHERE ProjectId IN (SELECT Id FROM target));
   DELETE FROM Invitations WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM JoinRequests WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM ProjectMembers WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM ProjectImages WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM AuditEvents WHERE ProjectId IN (SELECT Id FROM target);
   DELETE FROM Projects WHERE Id IN (SELECT Id FROM target);
   INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
     SELECT lower(hex(randomblob(16))), 'project_deleted_by_hand', NULL, NULL, 'project:' || Id, NULL, strftime('%Y-%m-%d %H:%M:%f', 'now') FROM target;
   PRAGMA foreign_key_check;
   COMMIT;
   SQL
   ```
   It prints nothing when it worked (`foreign_key_check` prints a row for any
   dangling reference). The people who were in the project keep their accounts
   (name and email address); delete one with the next task if they ask.
4. Check, then start the API:
   ```
   sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT COUNT(*) FROM Projects WHERE Id = '$PROJECT_ID' COLLATE NOCASE;"
   sudo ls -l "$data"
   docker compose up -d
   ```
   The count must be `0`, and `ls` must show no `idea-discovery.db-wal` or `-shm`
   file left behind by `sudo` (if one is there, `sudo chown 1654:1654` it, or the
   API cannot open it).
5. Delete the copy once you have checked, and no later than a week on:
   `sudo rm "$data"/backups/before-deletion-*.db`. It still holds what you deleted.

### Delete one person's account

For someone who asks to be deleted and has no messages left in any project (delete
their projects first, above). The consultant is never matched. If the person still
wrote messages, the database refuses (`FOREIGN KEY constraint failed`) and nothing
changes: their words are part of a shared conversation, and removing them is your
decision, not a script's. Stop the API and take a copy as in steps 1 and 2 above, then:
```
PERSON_EMAIL='someone@example.com'
sudo sqlite3 "$data/idea-discovery.db" <<SQL
.bail on
PRAGMA foreign_keys = ON;
BEGIN IMMEDIATE;
CREATE TEMP TABLE target (Id TEXT);
INSERT INTO target SELECT Id FROM Users WHERE Email = '$PERSON_EMAIL' COLLATE NOCASE AND IsConsultant = 0;
CREATE TEMP TABLE one_person (n INTEGER CHECK (n = 1));
INSERT INTO one_person SELECT COUNT(*) FROM target;
DELETE FROM SignInTokens WHERE UserId IN (SELECT Id FROM target);
DELETE FROM SignInTokens WHERE InvitationId IN
  (SELECT Id FROM Invitations WHERE Email = '$PERSON_EMAIL' COLLATE NOCASE OR AcceptedUserId IN (SELECT Id FROM target));
DELETE FROM Invitations WHERE Email = '$PERSON_EMAIL' COLLATE NOCASE OR AcceptedUserId IN (SELECT Id FROM target);
DELETE FROM JoinRequests WHERE UserId IN (SELECT Id FROM target) OR UncheckedEmail = '$PERSON_EMAIL' COLLATE NOCASE;
DELETE FROM UserSessions WHERE UserId IN (SELECT Id FROM target);
DELETE FROM ProjectMembers WHERE UserId IN (SELECT Id FROM target);
DELETE FROM AuditEvents WHERE ActorUserId IN (SELECT Id FROM target);
DELETE FROM Users WHERE Id IN (SELECT Id FROM target);
INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
  VALUES (lower(hex(randomblob(16))), 'person_deleted_by_hand', NULL, NULL, NULL, NULL, strftime('%Y-%m-%d %H:%M:%f', 'now'));
PRAGMA foreign_key_check;
COMMIT;
SQL
```
Then check and start the API as in step 4 above.

### What stays behind

Deleted data stays in Hetzner's backups for up to 7 days and in pre-update copies
(and the copy you took above) for up to 30 days, and `latest-consistent.db` holds
it until the next hourly copy. Resend and Anthropic keep what they hold as the
privacy notice says; deleting here does not reach them. Tell the person this when
you confirm the deletion. Writing the date and what you did in your own notes is
enough; the app's log of actions records that a deletion happened, with no
personal data in it.

## 9. Before real owners: the release gate

This deployment holds **test participants and invented data only** until you have
done everything below. Real business owners join at Milestone 2a (see the
2026-12-02 release-gate row in [decisions.md](decisions.md)).

**Done in the app:**

- The privacy notice, in English and Turkish, at `/privacy`, linked (with no
  "accept" step) from the signed-out home, the sign-in page, the ask-to-join page
  and the room. It names the person responsible and the contact from the two
  `Privacy__` settings, Hetzner, Resend and Anthropic.
- Retention: sign-in and audit IP addresses and devices are blanked after 30 days;
  pre-update and rolled-back database copies are deleted after 30 days; Hetzner
  keeps seven daily backups.
- An hourly consistent database copy, `backups/latest-consistent.db`.

**Yours to do by hand, before the first real owner:**

1. Set `Privacy__ControllerName` and `Privacy__ContactEmail` (step 6), update, and
   open `https://rooms.<your domain>/privacy` in both languages. Check the name and
   address are right.
2. Switch on Hetzner Backups and conclude Hetzner's data-processing agreement
   ("Backups and restore").
3. Test one restore on a temporary server and write down the date.
4. After a few minutes, `docker compose logs api | grep "consistent copy"` shows
   the first copy, and `sudo ls -l /srv/idea-discovery/data/backups` shows
   `latest-consistent.db`.
5. The AI assistant is not part of this change. Before it is switched on, the
   notice's Anthropic section must still match Anthropic's terms (checked
   2026-12-02, see [integrations.md](integrations.md#claude-api)).

Until deletion exists in the app (M4), a request to delete someone's data is
carried out by hand ("Handling a privacy request").

See the release-gate row in [decisions.md](decisions.md).
