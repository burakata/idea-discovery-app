# Deploying the app

A step-by-step guide for Burak. You do every server, DNS and account step
yourself; nothing here goes into the repository. Wherever you see
`example.com`, use your own domain: it lives only in the server's settings.

What you end up with: one small server in Finland (Hetzner, Helsinki) running two Docker
containers. **Caddy** answers on `https://rooms.<your domain>`, fetches the
HTTPS certificate by itself and passes `/api` to the **API**. The database is
a file on the server's disk. The images are built and published by CI (see
[integrations.md](integrations.md)).

**Milestone 2a's release gate was passed on 7 December 2026 (build eb8e586), so
real business owners may now join.** The notice, the retention rules and the
hourly consistent database copy are in the app; Hetzner Backups, a tested
restore and the data-processing agreements were done by hand. See step 9.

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

## 4. Resend: sending the app's emails

Resend sends the sign-in, invitation and “something is waiting” emails. Its free plan allows 100 emails a day, and the notification emails count towards that.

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
   - `Ai__Provider`: `Anthropic`.
   - `Ai__Model`: the model the Lead uses, `claude-opus-5-5`.
   - `Ai__Anthropic__ApiKey`: an Anthropic API key (Anthropic Console, API keys).
     Set a monthly spend limit in the Console too, so a mistake or a flood of
     messages cannot cost more than you decided.
   - Optional limits on the Lead's calls, with their defaults:
     `Ai__MaxDraftsPerProjectPerHour` (20), `Ai__MaxDraftsPerDay` (200) and
     `Ai__MaxLeadCallsPerPersonPerHour` (10: the drafts one owner's messages can ask
     for in an hour within one project, so one person cannot use the project's
     whole hour; Burak is never limited by it),
     `Ai__MaxLeadCallsPerPersonPerDay` (50: the same per owner over 24 hours, across
     all projects, so one person cannot use up the app's daily drafts) and
     `Ai__MaxTranslationsPerPersonPerDay` (50: the translations of one owner's
     words over 24 hours, across all projects; past it their messages stay in the
     original language only). Each is a whole number above zero.

   **Set both `Privacy__` settings before you update to the build that has the
   privacy notice, and the three `Ai__` settings before you update to the build that
   has the Lead.** Without them the API refuses to start and names the missing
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

**Update** to a new build with the deploy script, from your computer. **The first update to a
build with the privacy notice:** add `Privacy__ControllerName` and `Privacy__ContactEmail`
to `.env` first (step 6), or the new API will not start and the app stays down until you
add them and run `docker compose up -d`. **The first update to a build with the Lead (the
AI assistant):** add `Ai__Provider` (`Anthropic`), `Ai__Model` (`claude-opus-5-5`) and
`Ai__Anthropic__ApiKey` to `.env` first (step 6), or the new API will not start and the
app stays down until you add them and run `docker compose up -d`. Set a monthly spend
limit in the Anthropic Console before the first update.

### The deploy script

Once, on your computer:

1. Install the GitHub command-line tool (`winget install GitHub.cli`) and sign in with
   `gh auth login`. The script uses it to read CI's results; it changes nothing on GitHub.
2. Copy `tools/deploy.example.psd1` to `tools/deploy.local.psd1` and fill in the server's
   address and your user (`burak`). Git ignores that file, so the address never reaches the
   repository. Instead of the file you can set `IDR_DEPLOY_HOST` and `IDR_DEPLOY_USER` as
   environment variables; they win over it. The address can also be a `Host` alias from your
   SSH config.
3. If your SSH key has a passphrase, add it to the Windows ssh-agent once
   (`ssh-add`), or the script asks for the passphrase at each of its four connections.
   It uses Windows' own `ssh`, `scp` and `tar`, even when started from Git Bash.
4. Make sure the server has the `sqlite3` tool (`sudo apt install -y sqlite3`); the
   script checks and stops without it, because a rollback needs it.

Then, for each update, from the repository folder:

```powershell
powershell -File tools/deploy.ps1 -DryRun
```

```powershell
powershell -File tools/deploy.ps1
```

The script:

- picks the newest commit on `main` whose CI run passed **and** whose **Publish images**
  job succeeded, checked with `gh`. A quick merge after another can cancel the earlier
  run, so that commit was never published; the script skips it and says why. To deploy a
  particular commit, add `-Commit <id>`: it refuses one that is not on `main` or whose
  images were not published.
- takes the deploy files from that commit, not from your working folder: `update.sh`,
  `rollback.sh`, `cleanup.sh`, `lib.sh`, `docker-compose.yml` and `.env.example`. The
  Caddyfile is built into the web image, so it never needs copying.
- checks the server, reading nothing secret: that `.env` exists (it never reads or copies
  it), that `sqlite3` and Docker are there, and which build runs. It refuses the build that
  already runs, and an older one: going back is a rollback (below).
- shows what it will do. With `-DryRun` it stops there, having changed nothing.
  Otherwise it asks you to type `yes`.
- copies each file by name to a staging folder on the server, moves them into place, then
  runs `./update.sh <id>` there and shows its output. It stops at the first failure. If
  `update.sh` fails, follow its last lines: up to step 3/5 nothing was switched (start the
  API again with `docker compose up -d` if it was stopped); from step 4/5 on, go back with
  `./rollback.sh`, as below. The script prints the command with the right tag.

### By hand, if the script cannot run

Use a commit whose **Publish images** job in GitHub Actions is green. **If anything in
`deploy/` changed** since your last update (`update.sh`, `rollback.sh`,
`cleanup.sh`, `lib.sh` or `docker-compose.yml`), copy those files to the server first, from a
checkout of the same commit: the server keeps the copies from step 6 and never refreshes
them itself. Copy the files, not the folder (`scp -r deploy` would put a second `deploy`
inside the existing one). The command names each file, so it works the same from
PowerShell, and the server's `.env` is never touched:

```
scp deploy/update.sh deploy/rollback.sh deploy/cleanup.sh deploy/lib.sh deploy/docker-compose.yml deploy/.env.example burak@<server IPv4>:~/idea-discovery/
ssh burak@<server IPv4> 'chmod +x ~/idea-discovery/*.sh'
```

Then, on the server:

```
cd ~/idea-discovery
./update.sh <full-commit-sha>
```

### What an update does, rolling back, and the rest

`update.sh` downloads the new images, stops the API, copies the database to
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

- **What you removed after the copy is removed again, before the app starts.** The
  restored database would let a removed member, a revoked invitation or a rejected join
  request back in. So, with the API still stopped, the script runs
  `sudo bash ./cleanup.sh replay` on the restored database and the one it replaced. That repeats
  member removals (unless the person was added again afterwards), invitation revocations,
  join-request rejections, and people and join requests you deleted by hand. It also
  removes invitations and join requests that the replaced database no longer has (the app
  never deletes them, only you do, so someone who joined after the copy and was then
  deleted would otherwise be left as a pending invitation or request), closes a pending
  invitation that was accepted after the copy by someone who is no longer a member, and
  puts each project's join link back as it was left (on or off, and the current code), so an
  old or leaked code does not work again. It works on a copy from before the summary was
  added too. It asks for your `sudo` password. It needs the `sqlite3` tool, installed once with
  `sudo apt install -y sqlite3`; the script checks for it, and for `cleanup.sh` beside it,
  before it changes anything. Only when this worked does it start the app.
- **When something is left for you, or it fails, the app stays closed.** A project or
  records you deleted by hand after the copy cannot be repeated by the script. If there are
  any, or if the replay fails, or the script stops for any other reason after the API was
  stopped, the app is not started and the web server is stopped too, so the site is fully
  closed; the script says so. The old build is already set, so `docker compose up -d`
  cannot start the bad one. What to do:
  - *Entries listed (exit 3):* do them by hand as "Restore for real" step 4 and "Handling a
    privacy request" explain (the replaced database is `backups/rolled-back-<time>.db`),
    then `docker compose up -d`.
  - *The replay failed (nothing changed):* read the error, fix the cause (a missing
    `sqlite3`, a wrong path, a full disk) and run the printed `sudo bash ./cleanup.sh replay ...`
    command again; then `docker compose up -d`.
  - *Committed, but the final VACUUM or checkpoint failed (exit 4):* the removals are done,
    but old values may still be readable in the file. Fix the cause and run the same
    `sudo bash ./cleanup.sh replay ...` command again: it is safe to repeat, changes nothing
    it already did, and lists again what is left to do by hand.
  - *Only if the replay cannot work at all:* start the app (`docker compose up -d`), list
    what was removed after the copy, and repeat each in the app **at once**. **Until that is
    done, a removed person who asks for a link could get in**, so do not tell anyone to sign in
    again first. The list (entries dated after the time in the name of the copy that was
    restored, `pre-update-<new-sha>-from-<previous-sha>-<time>.db`):
```
sudo sqlite3 -readonly /srv/idea-discovery/data/backups/rolled-back-<time>.db "SELECT CreatedAt, Action, Details FROM AuditEvents
   WHERE Action IN ('member_removed','invitation_revoked','join_rejected','person_deleted_by_hand',
     'join_request_deleted_by_hand','project_deleted_by_hand','records_deleted_by_hand',
     'join_link_off','join_link_renewed')
   ORDER BY CreatedAt;"
```
    A `member_removed` entry for someone who joined after the copy is not a member in the
    restored database, so there is nothing to remove: revoke their pending invitation instead.
    `Details` names a person as `user:<id>` (find the email with `SELECT Id, Email FROM Users;`
    the same way). Repeat each removal, revocation or rejection in the app, turn the join
    link off or renew it again where listed, and delete people with "Delete one person's
    account".

When it is done, ask people to request a new link (you can copy one from the People
screen). The scripts never print secrets.

**Where things are**

- Data, on the server: `/srv/idea-discovery/data` (owner uid 1654, mode 700,
  so use `sudo` to look): `idea-discovery.db` (the database), `keys/` (Data
  Protection keys), `backups/` (`latest-consistent.db`, a consistent copy the app
  makes every hour; the newest two pre-update copies and the newest two
  rolled-back databases, each deleted after 30 days; and the `before-deletion-*`
  copies you take for a privacy request, deleted after 7 days).
- Certificates: a Docker volume, kept by Docker.
- Settings: `~/idea-discovery/.env`.

**What the app does by itself.** A minute after it starts, and then every hour,
the API writes a consistent copy of the database to `backups/latest-consistent.db`
(log line "Made a consistent copy of the database"). Once a day (and at start)
it blanks the browser or device and IP address on sign-in records, audit entries
and join requests that are more than 30 days old (SQLite overwrites the old values
in the database file, and the write-ahead log is then emptied, so they cannot be read
back from either), and deletes `pre-update-*.db` and `rolled-back-*.db` copies (with
their `-wal` files) last written more than 30 days ago and `before-deletion-*.db`
copies last written more than 7 days ago. It touches nothing else: no messages, names
or times, and no other file.
A failure is logged as a warning and never stops the app.

**Logs** (from `~/idea-discovery`): `docker compose logs --tail 100 api`, and
`docker compose logs --tail 100 web` for Caddy. Add `-f` to follow them live.
Docker keeps the last 50 MB per service (five files of 10 MB). There is no log shipping.
See "Reading the logs" below for AI and email failures.

**Stop or start:** `docker compose stop` and `docker compose up -d`. The
containers also restart by themselves after a server reboot.

## Reading the logs

In production the API writes one JSON line per entry, with UTC times. Run these from
`~/idea-discovery`; `--since 24h` limits them to the last day.

- AI failures: `docker compose logs api --since 24h | grep '"ai_call ' | grep -v ' ok '`.
  Each line has the kind (`lead_draft`, `summary_proposals`, `translation`), the outcome
  (`ok`, `no_reply`, `failed`, `cap_reached`), project, conversation, model, duration in
  ms, an error code or exception type, and the provider's HTTP status when it gave one.
- Email failures: `docker compose logs api --since 24h | grep '"email_send ' | grep ' failed '`. Each line has
  the kind (`sign_in`, `invitation`, `added`), the attempts made (only failure lines carry
  it), the error type and
  Resend's status (a 401 or 403 means a wrong key or sender; check `Email__Resend__ApiKey`).
  All sends: `grep '"email_send '`.
- A dead worker: `docker compose logs api | grep -E 'worker_(started|stopped|crashed)'`.
  A crash stops the app, and Docker restarts it.

Never logged: message, summary or prompt text, the AI's replies, names, email addresses,
sign-in links or tokens, API keys, IP addresses (the app blanks those after 30 days, and
logs must not keep them; Caddy's error lines have them deleted in `deploy/Caddyfile`) and
SQL parameter values. Lines carry ids only. An error line from the database may still
include the statement text.

Docker's rotation keeps the newest 50 MB per service, which is months at this traffic. In
practice the logs end sooner: `update.sh` recreates the containers, and a recreated
container starts with empty logs. They are not part of the database backups.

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
days and in the copies made before an update or a restore for up to 30 days
(see "Handling a privacy request"). The privacy notice says so.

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
5. Optional, and worth doing once: test the real restore steps on this copy. Follow
   "Restore for real" below from step 2 (the file `latest-consistent.db` is already
   on this server), then run step 4 again.
6. **Delete the temporary server**: Console, the new server, **Delete**. Delete
   the `restore-test` firewall too if you will not use it again. Write down the
   date of the test and what you saw.

### Restore for real

Restoring puts the database back as it was when the copy was made. Everything since
is lost, and **access you took away since comes back**: removed members, revoked
invitations, rejected join requests and the deletions you made by hand. Sign-in links
and sessions made since may work again. So do it in this order, and let nobody in
until the last step.

**1. Choose the copy.**

- *The server or its disk is lost or broken.* The rebuilt disk holds the old
  `docker-compose.yml`, so Docker starts the containers by itself as soon as the server
  boots, and the old sign-in keys, links and sessions work again until you reset them in
  step 3. So close the server to the internet **before** you rebuild it. The server's
  normal firewall allows ports 80 and 443; a second firewall would not shut them (rules
  of several firewalls add up), so swap them. In the Hetzner Cloud Console:
  1. Firewalls, **Create Firewall**. Name `restore-ssh-only`. Inbound rules: keep only
     TCP 22 (SSH) and delete every other rule (including ICMP, 80 and 443). No outbound
     rules. Under **Apply to**, choose the server. Create it.
  2. Firewalls, your normal firewall, **Resources** (or **Apply to**): remove the server
     from it. The server now has only `restore-ssh-only`.
  3. Check from your own computer that the app is shut: `curl -m 10 -sS
     https://<your domain>/api/health` must time out or fail, not answer. (SSH keeps
     working.)

  *The Console's menus and button names above were not checked here, since no Hetzner
  account was used in writing this; if a name differs, look for the same thing: a
  firewall that lets only TCP 22 in, and nothing else, applied to the server.*

  Then **Rebuild**: the server, **Backups**, the menu of the newest backup, **Rebuild**
  (the server keeps its address and its firewalls; the disk is replaced by the backup).
  When it is back, look in the Console that the server still lists only
  `restore-ssh-only`, and repeat the `curl` check. Connect and stop the API **at once**,
  before step 2: `cd ~/idea-discovery && docker compose stop api`. The copy to use is
  `backups/latest-consistent.db` in the backup (at most an hour older than the backup).
  If the API ran for more than a minute before you stopped it, it has already replaced
  `latest-consistent.db` with a fresh copy of the restored database; that is fine if the
  check in step 2 passes. If it does not, rebuild again from an older backup.
- *The data is wrong* (something was deleted or changed by mistake, and the server is
  fine). Bad data is usually found more than an hour after it happened, and the hourly
  `latest-consistent.db` on the live server is replaced every hour, so by now it holds
  the bad data too. Do not use it. Pick the newest Hetzner backup from **before** the
  data went wrong: make a temporary server from it as in "Test a restore" (steps 1 and
  2), then on it `sudo cp /srv/idea-discovery/data/backups/latest-consistent.db ~/restore.db &&
  sudo chown burak ~/restore.db`, copy that file through your own computer to the real
  server's home folder (`scp burak@<temporary server>:restore.db .`, then
  `scp restore.db burak@<server>:restore.db`), delete it from your computer, and delete
  the temporary server. Only when the mistake is less than an hour old can you use the
  live `backups/latest-consistent.db`: stop the API first and go straight to step 2
  with it. This path needs no firewall change: the server was not rebuilt, you stop the
  API by hand in step 2, and Docker leaves a container that was stopped by hand stopped
  (unless the server reboots before step 5; if you must reboot, do the firewall swap
  above first).

**2. Stop the API and save the copy outside `backups/`.** The API must be stopped,
so the hourly copy cannot replace `latest-consistent.db` and nothing writes while you
copy. The saved file holds real data: you delete it in step 5.
```
cd ~/idea-discovery
docker compose stop api
data=/srv/idea-discovery/data
restore_from=~/restore.db
# Nothing saved there yet (a rebuilt server, or a mistake under an hour old): save the consistent copy.
[ -f "$restore_from" ] || sudo cp -p "$data/backups/latest-consistent.db" "$restore_from"
sudo sqlite3 -readonly "$restore_from" "PRAGMA integrity_check; SELECT COUNT(*) FROM Users; SELECT MAX(CreatedAt) FROM Messages;"
```
`integrity_check` must print `ok`, and the newest message must be the date you expect.

**3. Put the copy in place, and end every old session and link.** The replaced
database is kept aside as `rolled-back-<time>.db`. `touch` gives it today's date,
because `mv` keeps the old one and the app deletes `rolled-back-*` copies by date.
Then, as `rollback.sh` does, a new `Auth__TokenKey` makes every unused sign-in link
stop matching, and removing the Data Protection keys makes every session cookie
unreadable:
```
. ./lib.sh
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
sudo mv "$data/idea-discovery.db" "$data/backups/rolled-back-$stamp.db"
sudo touch "$data/backups/rolled-back-$stamp.db"
if sudo test -f "$data/idea-discovery.db-wal"; then
  sudo mv "$data/idea-discovery.db-wal" "$data/backups/rolled-back-$stamp.db-wal"
  sudo touch "$data/backups/rolled-back-$stamp.db-wal"
fi
sudo rm -f "$data/idea-discovery.db-shm"
sudo cp "$restore_from" "$data/idea-discovery.db"
sudo chown 1654:1654 "$data/idea-discovery.db"
sudo chmod 600 "$data/idea-discovery.db"
set_env Auth__TokenKey "$(openssl rand -base64 48 | tr -d '\n')"
sudo rm -rf "$data/keys"
sudo install -d -o 1654 -g 1654 -m 700 "$data/keys"
```
Keep at most the newest two `rolled-back-*` databases; the app deletes each after 30 days.

**4. Redo what the restore undid, with the API still stopped.** The copy knows nothing of
what you did after it was made, and the restored database would let a removed member
request a new link as soon as the API starts. So redo it first. `cleanup.sh replay` (the
same script `rollback.sh` runs; copy it as for an update) reads the log of actions and the
tables of the database you just moved aside (`rolled-back-*`) and repeats, on the restored
one: every member removal, every invitation revocation, every join-request rejection, and
the deletions of a person's details and of join requests made by hand (running it twice
changes nothing). It also removes the invitations and join requests that the replaced
database no longer has (only a deletion by hand removes them), closes a pending invitation
accepted since by someone who is no longer a member, and restores each project's join link
(on or off, and its code) as the replaced database has it. It repeats a **member removal** only if the person was not added to that
project again afterwards (the replaced database has no membership that began after the
removal). The other actions are matched by the id of the invitation, request or person, and
a re-invite or a new request always gets a new id, so a later one is never undone. The
deletion of a person is the same set of statements as "Delete one person's account", driven
by the log instead of by a pasted id. It needs the `sqlite3` tool
(`sudo apt install -y sqlite3`).

**Before you run it, read what it would not repeat, and what it would repeat.** If one of the
entries is the very mistake you are undoing (in the "data is wrong" path, say a person or
project deleted by hand by mistake), do **not** run the script: it would repeat that
deletion. List the entries first:
```
sudo sqlite3 -readonly "$data/backups/rolled-back-$stamp.db" "SELECT CreatedAt, Action, Details FROM AuditEvents
  WHERE Action IN ('project_deleted_by_hand','person_deleted_by_hand','join_request_deleted_by_hand','records_deleted_by_hand') ORDER BY CreatedAt;"
```
If the mistake is among them, repeat the other actions one by one instead (for a person,
`sudo ./cleanup.sh delete-person "$data/idea-discovery.db" <person-id>`, and the same with
`--with-messages` where that was done). Otherwise run it from `~/idea-discovery`:
```
sudo ./cleanup.sh replay "$data/idea-discovery.db" "$data/backups/rolled-back-$stamp.db"
```
A run that worked prints exactly one line from SQLite, `0|0|0` (the checkpoint's three
numbers), then its own message. Every other statement prints nothing. An error from SQLite
means the script stopped before the commit and **nothing was changed**: read it, fix the
cause and run it again (the copy you saved also lets you start again from step 3). If it says
the changes were **committed** but the final VACUUM or checkpoint failed (exit code 4), the
removals are done: fix the cause and run the same `cleanup.sh replay` command again (it is
safe to repeat, changes nothing it already did, and lists what is left). Only if the script cannot work at all, use the audit-log
query in section 8 ("Roll back") and repeat each entry in the app before anyone signs in
again.

**Exit code 3.** The script repeated everything it can, but it then lists, with their
dates, the entries in the replaced database that it cannot repeat and that happened after
the copy: `project_deleted_by_hand` (repeat each with "Delete a project with everything
in it", finding the project again in the replaced database; your own notes of requests you
carried out are the second source) and `records_deleted_by_hand` (see "Limit or object"
below). This list replaces a separate query for those two. Do those by hand before step 5.
Anyone you removed another way is in the same log (`SELECT CreatedAt, Action, Details FROM
AuditEvents ORDER BY CreatedAt;`; `Details` names a person as `user:<id>`, find the email with
`SELECT Id, Email, DisplayName FROM Users;`).

**5. Then let people in.** Start the API (`docker compose up -d`), check its health (step 4 of
"Test a restore"), sign in yourself, and look at the People screen. If you used the firewall
swap in step 1, undo it only now, when the new token key, the cleared keys and the redo are
all done: Firewalls, your normal firewall, apply it to the server again, then remove the
server from `restore-ssh-only` (and delete that firewall if you will not use it again);
check that `https://<your domain>/api/health` answers again. Ask people to request a new
link (you can copy one there). Delete the file you saved: `rm ~/restore.db` (and any copy of it
on your own computer).

## Handling a privacy request

Until the app can delete data itself (M4), Burak does it by hand on the server. The SQL
below was written against this schema: every foreign key is `RESTRICT` except the
project image, which cascades, so the database refuses a delete that would leave
something pointing at nothing, and then nothing is changed.

**What was tested, and what was not.** The person deletion (`cleanup.sh delete-person`) and
the replay after a restore (`cleanup.sh replay`) are run by the API's tests (and in CI) with
the real `sqlite3` command-line tool, on databases made by the app's own migrations and
filled with invented people, messages and sessions: they remove what they should, leave
other people's data alone, refuse a wrong or consultant id and change nothing then, and a
second replay changes nothing, and it works on a copy from before the summary tables existed. The scripts for a **project**, for **records** and for **join
requests** below are checked only as before: their logic was run with Python's `sqlite3`
module on such a database, and they were **not** run with the command-line tool, so their
`.bail on` line (stop at the first error) has not been seen working. That is why each script
runs first on a trial copy: look at what it prints and at the counts before it touches the
live database. A script that worked prints exactly one line, `0|0|0`: the three numbers that
`PRAGMA wal_checkpoint(TRUNCATE)` reports (busy, log size, pages moved), all zero because
the log was emptied. Every other statement in it prints nothing when it works. If it
prints anything else (an error, or a row from `foreign_key_check`), stop and do not run
it on the live database.

The person writes to the address in `Privacy__ContactEmail`. Check who they are before you
give or delete anything (write back to the address you invited, not to one in their
message).

### Find the person

Their data is found by their id, because someone who joined by asking has no email
address. List the accounts:
```
data=/srv/idea-discovery/data
sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT u.Id, u.DisplayName, u.Email, u.CreatedAt, group_concat(p.TitleEn, ', ') AS Projects
  FROM Users u LEFT JOIN ProjectMembers pm ON pm.UserId = u.Id LEFT JOIN Projects p ON p.Id = pm.ProjectId
  GROUP BY u.Id ORDER BY u.CreatedAt;"
```
A person who joined by asking has an empty `Email`; recognise them by name, project and
date, and check with them. Copy their `Id` into `PERSON_ID` below. Never match on a
name or an address typed in a join request: nothing typed there is checked.

### Limit or object

The notice promises two more rights. Neither needs a new script, but both need an answer
within one month, like the others.

**Limit how their data is used (restriction).** The app has no switch for this, so be
honest about what you can do: until the matter is settled, do not use the person's
messages, name or email address for anything beyond keeping the project running (do not
copy them into summaries, exports or the AI instructions, and do not send them anything
new), and keep their data as it is (do not delete it, unless they then ask). Write in your
own notes the date, what they asked and what you stopped doing, and tell them when you
lift it (GDPR Art. 18 requires you to tell them first). If they want their messages hidden
from the others now, that is a deletion: use "Delete one person's account".

**Object to our keeping sign-in records, join-request records and the log of actions.**
Where the person has an account, delete those records and keep the account, membership and
messages: their sessions (they are signed out and ask for a new link), unused sign-in
links, the log entries they made, and their join requests with the entries about them.
Whether or not they have an account, also run "Delete join requests linked to no account"
for any earlier requests they confirm are theirs (an expired or rejected request is linked
to no account, so the script below does not reach it). Do "Before you delete anything" first, find the id as above, and run on the trial
copy first. It reuses statements of `cleanup.sh delete-person`, and records `records_deleted_by_hand`
with `user:<id>`:
```
PERSON_ID='paste-the-id-here'
delete_records() { sudo sqlite3 "$1" <<SQL
.bail on
PRAGMA foreign_keys = ON;
BEGIN IMMEDIATE;
CREATE TEMP TABLE target (Id TEXT);
INSERT INTO target SELECT Id FROM Users WHERE Id = '$PERSON_ID' COLLATE NOCASE AND IsConsultant = 0;
CREATE TEMP TABLE one_person (n INTEGER CHECK (n = 1));
INSERT INTO one_person SELECT COUNT(*) FROM target;
CREATE TEMP TABLE target_request (Id TEXT);
INSERT INTO target_request SELECT Id FROM JoinRequests WHERE UserId IN (SELECT Id FROM target);
DELETE FROM SignInTokens WHERE UserId IN (SELECT Id FROM target);
DELETE FROM AuditEvents WHERE ActorUserId IN (SELECT Id FROM target)
  OR EXISTS (SELECT 1 FROM target_request r WHERE AuditEvents.Details LIKE 'request:' || lower(r.Id) || '%');
DELETE FROM JoinRequests WHERE Id IN (SELECT Id FROM target_request);
DELETE FROM UserSessions WHERE UserId IN (SELECT Id FROM target);
INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
  SELECT lower(hex(randomblob(16))), 'records_deleted_by_hand', NULL, NULL, 'user:' || lower(Id), NULL, strftime('%Y-%m-%d %H:%M:%f', 'now') FROM target;
PRAGMA foreign_key_check;
COMMIT;
VACUUM;
PRAGMA wal_checkpoint(TRUNCATE);
SQL
}
delete_records "$trial"
diff <(counts "$before") <(counts "$trial")
```
It prints exactly one line, `0|0|0`; the `diff` shows lower `UserSessions`, `JoinRequests`,
`SignInTokens` and `AuditEvents` (plus one new record) and nothing else. Then run it on the
live database, compare, check, start the API and delete the copies as for the other tasks.
New sign-ins are recorded again from then on: tell the person.

### Give someone a copy of their data

With the API running, read-only. Times are UTC. The consultant's instructions for the AI are kept as versions (`ProjectInstructionVersions`, every version is kept) and what he typed for the idea page and the next conversation (job flow, similar businesses, idea snapshot, and next-conversation topic and questions: `OutputVersions`, every version is kept) may mention the person: read those of the person's projects for mentions of them and leave those parts out of the copy.
```
PERSON_ID='paste-the-id-here'
sudo sqlite3 -readonly -json "$data/idea-discovery.db" <<SQL > ~/their-data.json
SELECT 'account' AS what, Id, Email, DisplayName, UiLanguage, CreatedAt FROM Users WHERE Id = '$PERSON_ID' COLLATE NOCASE;
SELECT 'project' AS what, p.TitleEn AS Project, pm.Role, pm.JoinedAt FROM ProjectMembers pm
  JOIN Projects p ON p.Id = pm.ProjectId WHERE pm.UserId = '$PERSON_ID' COLLATE NOCASE;
SELECT 'message' AS what, p.TitleEn AS Project, c.Number AS Conversation, m.Sequence, m.CreatedAt, m.Language, m.Text FROM Messages m
  JOIN Conversations c ON c.Id = m.ConversationId JOIN Projects p ON p.Id = c.ProjectId
  WHERE m.AuthorId = '$PERSON_ID' COLLATE NOCASE ORDER BY m.CreatedAt;
SELECT 'translation' AS what, t.Language, t.Text, t.CreatedAt FROM MessageTranslations t
  JOIN Messages m ON m.Id = t.MessageId WHERE m.AuthorId = '$PERSON_ID' COLLATE NOCASE;
SELECT 'correction translation' AS what, t.Language, t.Text, t.CreatedAt FROM SummaryCorrectionTranslations t
  JOIN SummaryReactions r ON r.Id = t.ReactionId WHERE r.UserId = '$PERSON_ID' COLLATE NOCASE;
SELECT 'summary reaction' AS what, p.TitleEn AS Project, st.TextEn AS Statement, r.Kind, r.Correction, r.CorrectionLanguage, r.CreatedAt, r.UpdatedAt FROM SummaryReactions r
  JOIN SummaryStatements st ON st.Id = r.StatementId JOIN Projects p ON p.Id = st.ProjectId
  WHERE r.UserId = '$PERSON_ID' COLLATE NOCASE ORDER BY r.CreatedAt;
SELECT 'summary statement said by them' AS what, p.TitleEn AS Project, st.TextEn AS Statement, st."Group", st.CreatedAt FROM SummaryStatementSpeakers sp
  JOIN SummaryStatements st ON st.Id = sp.StatementId JOIN Projects p ON p.Id = st.ProjectId
  WHERE sp.UserId = '$PERSON_ID' COLLATE NOCASE AND st.RemovedAt IS NULL ORDER BY st.CreatedAt;
SELECT 'invitation' AS what, Email, DisplayName, Language, CreatedAt, ExpiresAt, RevokedAt, AcceptedAt FROM Invitations
  WHERE AcceptedUserId = '$PERSON_ID' COLLATE NOCASE
     OR Email = (SELECT Email FROM Users WHERE Id = '$PERSON_ID' COLLATE NOCASE) COLLATE NOCASE;
SELECT 'join request' AS what, Name, UncheckedEmail, State, CreatedAt, Device, IpAddress FROM JoinRequests
  WHERE UserId = '$PERSON_ID' COLLATE NOCASE;
SELECT 'sign-in' AS what, CreatedAt, ExpiresAt, RevokedAt, LastSeenAt, Device, IpAddress FROM UserSessions
  WHERE UserId = '$PERSON_ID' COLLATE NOCASE;
SELECT 'log' AS what, CreatedAt, Action, Details, IpAddress FROM AuditEvents
  WHERE ActorUserId = '$PERSON_ID' COLLATE NOCASE ORDER BY CreatedAt;
SQL
```
The file holds one list per kind of data (empty ones are left out). Read it before you
send it. Sign-in links are stored only as hashes, so there is nothing to give from them.
Messages from other people in the same conversation are not this person's data and are
not included, and neither are join requests the person did not make. A join request that
was never approved is linked to no account, so it is not here; if the person says they
made one, find it (`SELECT Id, ProjectId, Name, UncheckedEmail, CreatedAt FROM JoinRequests
WHERE UserId IS NULL;`) and add only what they confirm is theirs. Send the file to the
person's own address, then delete it (`rm ~/their-data.json`).

### Before you delete anything (every task below)

Stop the API, so nothing writes. Take **two** copies: one to go back to, one to try the
script on first. Both are named `before-deletion-*.db`; the app deletes each seven days
after it was made. Then define the helper that shows the row counts of a database:
```
cd ~/idea-discovery
docker compose stop api
data=/srv/idea-discovery/data
stamp="$(date -u +%Y%m%dT%H%M%SZ)"
before="$data/backups/before-deletion-$stamp.db"
trial="$data/backups/before-deletion-$stamp-trial.db"
sudo sqlite3 "$data/idea-discovery.db" ".backup '$before'"
sudo sqlite3 "$data/idea-discovery.db" ".backup '$trial'"
counts() { sudo sqlite3 -readonly "$1" "
SELECT 'Users', COUNT(*) FROM Users
UNION ALL SELECT 'Projects', COUNT(*) FROM Projects
UNION ALL SELECT 'ProjectMembers', COUNT(*) FROM ProjectMembers
UNION ALL SELECT 'ProjectInstructionVersions', COUNT(*) FROM ProjectInstructionVersions
UNION ALL SELECT 'OutputVersions', COUNT(*) FROM OutputVersions
UNION ALL SELECT 'Invitations', COUNT(*) FROM Invitations
UNION ALL SELECT 'JoinRequests', COUNT(*) FROM JoinRequests
UNION ALL SELECT 'SignInTokens', COUNT(*) FROM SignInTokens
UNION ALL SELECT 'UserSessions', COUNT(*) FROM UserSessions
UNION ALL SELECT 'Conversations', COUNT(*) FROM Conversations
UNION ALL SELECT 'Messages', COUNT(*) FROM Messages
UNION ALL SELECT 'MessageTranslations', COUNT(*) FROM MessageTranslations
UNION ALL SELECT 'LeadDrafts', COUNT(*) FROM LeadDrafts
UNION ALL SELECT 'Questions', COUNT(*) FROM Questions
UNION ALL SELECT 'QuestionOptions', COUNT(*) FROM QuestionOptions
UNION ALL SELECT 'SummaryStatements', COUNT(*) FROM SummaryStatements
UNION ALL SELECT 'SummaryStatementVersions', COUNT(*) FROM SummaryStatementVersions
UNION ALL SELECT 'SummaryStatementSpeakers', COUNT(*) FROM SummaryStatementSpeakers
UNION ALL SELECT 'SummaryReactions', COUNT(*) FROM SummaryReactions
UNION ALL SELECT 'SummaryCorrectionTranslations', COUNT(*) FROM SummaryCorrectionTranslations
UNION ALL SELECT 'SummaryProposalRuns', COUNT(*) FROM SummaryProposalRuns
UNION ALL SELECT 'SummaryProposals', COUNT(*) FROM SummaryProposals
UNION ALL SELECT 'SummaryProposalSources', COUNT(*) FROM SummaryProposalSources
UNION ALL SELECT 'SummaryStatementSources', COUNT(*) FROM SummaryStatementSources
UNION ALL SELECT 'AgentRuns', COUNT(*) FROM AgentRuns
UNION ALL SELECT 'AgentRunSources', COUNT(*) FROM AgentRunSources
UNION ALL SELECT 'TranslationSpends', COUNT(*) FROM TranslationSpends
UNION ALL SELECT 'AuditEvents', COUNT(*) FROM AuditEvents;
"; }
```
After each run, `diff <(counts "$before") <(counts "$X")` (with `$X` the database you ran
it on) lists only the tables whose row count changed. They must be exactly what you meant
to remove, and nothing else.

### Delete a project with everything in it

1. Find the project's id: `sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT Id, TitleEn, CreatedAt FROM Projects;"`
2. Define the script as a function (it takes the database to run on). All of it runs in
   one transaction; with `.bail on` any error stops it and the transaction is rolled back
   when `sqlite3` exits. The first check stops it unless exactly one project matches the
   id. After the commit, `VACUUM` and the checkpoint make SQLite rewrite the file and
   empty its log, so the deleted rows are not left readable in free pages or in the log.
```
PROJECT_ID='paste-the-id-here'
delete_project() { sudo sqlite3 "$1" <<SQL
.bail on
PRAGMA foreign_keys = ON;
BEGIN IMMEDIATE;
CREATE TEMP TABLE target (Id TEXT);
INSERT INTO target SELECT Id FROM Projects WHERE Id = '$PROJECT_ID' COLLATE NOCASE;
CREATE TEMP TABLE one_project (n INTEGER CHECK (n = 1));
INSERT INTO one_project SELECT COUNT(*) FROM target;
DELETE FROM LeadDrafts WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM SummaryProposalSources WHERE ProposalId IN (SELECT Id FROM SummaryProposals WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryStatementSources WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryProposals WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM SummaryProposalRuns WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM AgentRunSources WHERE RunId IN (SELECT Id FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM AgentRuns WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM SummaryCorrectionTranslations WHERE ReactionId IN
  (SELECT r.Id FROM SummaryReactions r JOIN SummaryStatements st ON st.Id = r.StatementId WHERE st.ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryReactions WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryStatementSpeakers WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryStatementVersions WHERE StatementId IN (SELECT Id FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM SummaryStatements WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM OutputVersions WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM MessageTranslations WHERE MessageId IN
  (SELECT m.Id FROM Messages m JOIN Conversations c ON c.Id = m.ConversationId WHERE c.ProjectId IN (SELECT Id FROM target));
-- Questions point at their messages and answers point at their options: unlink, then options, then questions.
UPDATE Messages SET AnswersOptionId = NULL WHERE ConversationId IN (SELECT Id FROM Conversations WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM QuestionOptions WHERE QuestionId IN (SELECT Id FROM Questions WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM Questions WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM Messages WHERE ConversationId IN (SELECT Id FROM Conversations WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM Conversations WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM SignInTokens WHERE InvitationId IN (SELECT Id FROM Invitations WHERE ProjectId IN (SELECT Id FROM target));
DELETE FROM Invitations WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM JoinRequests WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM ProjectMembers WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM ProjectImages WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM ProjectInstructionVersions WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM AuditEvents WHERE ProjectId IN (SELECT Id FROM target);
DELETE FROM Projects WHERE Id IN (SELECT Id FROM target);
INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
  SELECT lower(hex(randomblob(16))), 'project_deleted_by_hand', NULL, NULL, 'project:' || Id, NULL, strftime('%Y-%m-%d %H:%M:%f', 'now') FROM target;
PRAGMA foreign_key_check;
COMMIT;
VACUUM;
PRAGMA wal_checkpoint(TRUNCATE);
SQL
}
```
3. **Trial first.** Run it on the trial copy and compare:
```
delete_project "$trial"
diff <(counts "$before") <(counts "$trial")
```
   It prints exactly one line, `0|0|0` (from the checkpoint), when it worked; the
   `diff` then lists the tables that changed. `Projects` must be one lower, and the other
   lines only what belonged to that project (`LeadDrafts`: all of the project's drafts, the
   Lead's private proposals; the `Summary...` tables: the project's summary statements,
   their versions, who said them, the owners' reactions and corrections, the translations of those corrections, the Lead's summary suggestions and their runs, and the links from suggestions and statements to messages; `TranslationSpends` is unchanged (only counts and times, no personal data); `AuditEvents`: the project's entries, less the one new record). If anything else is printed or
   the differences surprise you, stop here.
4. **Then the real one**, and the same comparison:
```
delete_project "$data/idea-discovery.db"
diff <(counts "$before") <(counts "$data/idea-discovery.db")
```
   The differences must equal the trial's. The people who were in the project keep their
   accounts (name and email address); delete one with the next task if they ask.
5. Check, then start the API:
```
sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT COUNT(*) FROM Projects WHERE Id = '$PROJECT_ID' COLLATE NOCASE;"
sudo ls -l "$data"
docker compose up -d
```
   The count must be `0`, and `ls` must show no `idea-discovery.db-wal` or `-shm` file
   left behind by `sudo` (if one is there, `sudo chown 1654:1654` it, or the API cannot
   open it).
6. When you have checked, delete the copies: `sudo rm "$data"/backups/before-deletion-*`.
   They still hold what you deleted; the app removes them after seven days if you forget.

### Delete one person's account

For someone who asks to be deleted. The consultant is never matched. Do "Before you
delete anything" above first, then:

**What it does by default.** It removes the person's sign-in records, sessions, invitations,
join requests linked to their account, memberships and the entries in the log of actions
that they made. Their **summary reactions and corrections** (what they marked Right or Not right, and any correction they typed) and their "said by" links are deleted, whatever is done with the messages; the statements themselves are Burak's and stay. Their **messages stay** in the conversation, so the others' conversation
still makes sense, but the account row they point at is blanked in place: no name, no
email address, no language. The discussion shows such a message as written by a "Former
participant", with the label that the writer has left. This is cleaner than a shared
placeholder account: no extra row to explain, no fixed English name in a Turkish room (the
screen picks the words from its own strings), and two former participants stay two
different writers. (This was checked on the API: a message whose author has no
membership, name or email address is still returned and shown.)

The deletion does not touch the consultant's instructions for the AI (`ProjectInstructionVersions`, every version is kept) or what he typed for the idea page and the next conversation (job flow, similar businesses, idea snapshot, and next-conversation topic and questions: `OutputVersions`, every version is kept): read those of the person's projects for mentions of them and redact them by hand. Only the person's id on those rows is cleared. A draft of an output (snapshot, guide, job flow or similar businesses) that an AI role wrote and Burak has not approved (waiting or rejected) is removed instead: every one in the person's projects, and with `--with-messages` in the conversations they wrote in. A draft he approved is a version like any other: read it too.

**The log of actions.** Rows the person made themselves (sign-ins, sign-outs, accepting an
invitation) and the rows of their join requests (the request, its approval or claim,
which hold their IP address) are **deleted**. Rows Burak made about them (adding them,
inviting them, removing them) are kept for the record, because they are Burak's own, but
hold no personal details afterwards: the script cuts the ` to:<hash>` part (a keyed hash of
the invited email address, kept to count invitations per address) from the entries that
name the person's user id or invitations, and what is left is an id of a blanked account.
The script adds one entry, `person_deleted_by_hand`, with `user:<id>` and whether the
messages were `kept` or `deleted`, so a restore can repeat the deletion.

**If the person also asks for their messages to be deleted,** add `--with-messages`
to the command below. Their messages and the translations of those messages are deleted, and then the
account row goes too. The Lead's drafts that answered one of those messages are deleted
with them. So are all the drafts that were not approved (waiting, rejected, closed or
failed) in every conversation the person wrote in, because a draft that was never published
may quote them. Other approved drafts stay: they point at the assistant messages that were
published, which stay as other people's messages that mention the person (the privacy
notice says so). An approved draft also keeps the model's unedited text, which Burak may
have trimmed before approving, so in those conversations the script sets that copy to the
published text. Drafts in conversations the person did not write in are not touched.
The Lead's summary suggestions are handled like the drafts: those not approved are deleted in
every conversation the person wrote in and wherever they rest on one of those messages, an approved
one keeps the wording Burak approved (its model original is set to it), and the links from
suggestions and summary statements to the deleted messages are deleted. In every case, with the
messages kept or not, the suggestions not approved in the projects the person is a member of, or
was (a removed member's reactions still lead to the project), are deleted: they can
restate the person's corrections, and they are short-lived and Burak's alone.
(When the messages stay, the drafts stay too: they quote only messages that are still
there.) The other messages keep their numbers. One rare effect: if the deleted message was the
last in its conversation, the next new message reuses its number, and a browser that was
open on the conversation may not show that one until the page is reloaded.

**Join requests linked to no account** (waiting, rejected or expired) are not touched here:
do the next task for them too, whether or not the person has an account.

**Before you run it, look at the summary.** The script deletes the person's reactions and
"said by" links, but the statements Burak wrote, and their earlier wordings, stay, and a
statement may still carry what the person said. List the statements they are named in, and
review or reword each one in the app (Burak's edit). Do it before the deletion: afterwards the
"said by" links are gone and the list is empty. Find the id as above:
```
PERSON_ID='paste-the-id-here'
sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT st.Id, p.TitleEn, st.\"Group\", st.Version, st.TextEn FROM SummaryStatementSpeakers sp
  JOIN SummaryStatements st ON st.Id = sp.StatementId JOIN Projects p ON p.Id = st.ProjectId
  WHERE sp.UserId = '$PERSON_ID' COLLATE NOCASE;"
```

Then run, from `~/idea-discovery` and in the same shell, **first on the trial copy**
(the script is `cleanup.sh`, copied as for an update; it needs the `sqlite3` tool,
`sudo apt install -y sqlite3`). It refuses, and changes nothing, if the id is not one
person (a typo, an unknown id, or the consultant). Add `--with-messages` for the case above:
```
sudo ./cleanup.sh delete-person "$trial" "$PERSON_ID"
diff <(counts "$before") <(counts "$trial")
```
It prints exactly one line, `0|0|0`, when it worked. `Users` is one lower, unless the
person has messages that stay (then it is unchanged, as their row is blanked, not removed);
`Messages` and `MessageTranslations` are unchanged when the messages stay and lower by
exactly the person's when they were deleted; `LeadDrafts` is unchanged when the messages
stay and lower by the drafts removed when they were deleted (the ones answering their
messages and the unapproved ones of the conversations they wrote in); `JoinRequests`,
`Invitations`, `ProjectMembers`, `UserSessions`, `SignInTokens` and `AuditEvents` change by
what was theirs; `SummaryReactions` and `SummaryStatementSpeakers` are lower by exactly
their reactions and "said by" links, `Questions` and `QuestionOptions` are unchanged (they belong to the assistant's messages; a deleted answer takes its link with it), `SummaryCorrectionTranslations` by the translations of those reactions' corrections, `SummaryProposals`, `SummaryProposalSources` and `SummaryStatementSources` are lower by the suggestions and links that rested on messages deleted with `--with-messages` (whether or not the messages are kept, the not-approved suggestions of the person's projects go), `AgentRuns` and `AgentRunSources` are lower by the specialist runs of the person's projects (whether or not the messages are kept) and, when the messages were deleted, of every conversation they wrote in, and `LeadDrafts` by the not-approved drafts made from those runs, `OutputVersions` by the not-approved snapshot and guide drafts of those projects (and conversations), and the other summary tables are unchanged. Look at the trial's account too:
`sudo sqlite3 -readonly "$trial" "SELECT Id, Email, DisplayName FROM Users WHERE Id = '$PERSON_ID' COLLATE NOCASE;"`
shows an empty email and name (or nothing). If it is right, run the same on the live
database and compare again:
```
sudo ./cleanup.sh delete-person "$data/idea-discovery.db" "$PERSON_ID"
diff <(counts "$before") <(counts "$data/idea-discovery.db")
sudo ls -l "$data"
```
Then do the next task for the person's join requests linked to no account, if there are
any. Finish as for a project: `ls` must show no `idea-discovery.db-wal` or `-shm` file left
behind by `sudo`, then `docker compose up -d`, and delete the copies. The API's log lines
(`email_send`) keep the person's user id until the containers are next recreated, so run an
update (or `docker compose up -d --force-recreate`) after a deletion if it should go at once.

### Delete join requests linked to no account

A join request that was never approved (waiting, rejected or expired) has no account, so
"Delete one person's account" cannot find it. It still holds the name and email address
typed into it, the device and the IP address, and its entries in the log of actions hold
the IP address. This applies to someone who has an account **and** to someone who has none
(rejected, never let in). Their messages do not exist, so there is nothing else to do for
the second kind.

1. List the requests that are linked to no account. Show the list to the person (or check
   it against what they told you: name, project, date) and write down **only the ids they
   confirm are theirs**. Nothing typed in a request is checked, so never choose by the
   typed name or address:
```
sudo sqlite3 -readonly "$data/idea-discovery.db" "SELECT r.Id, p.TitleEn AS Project, r.Name, r.UncheckedEmail, r.State, r.CreatedAt
  FROM JoinRequests r JOIN Projects p ON p.Id = r.ProjectId WHERE r.UserId IS NULL ORDER BY r.CreatedAt;"
```
2. Do "Before you delete anything" (stop the API, take the two copies, define `counts`), again
   if you have just run another deletion, so that the comparison shows only this one. Put the confirmed ids in `REQUEST_VALUES`, each in brackets, and run, first on
   the trial copy. The script refuses (and changes nothing) unless every id matches a request
   linked to no account. It deletes the requests and every entry in the log of actions about
   them (`request:<id>`: the request, its rejection), and records one
   `join_request_deleted_by_hand` entry per request with `request:<id>`, so a restore can
   repeat it:
```
REQUEST_VALUES="('paste-id-1'),('paste-id-2')"
delete_requests() { sudo sqlite3 "$1" <<SQL
.bail on
PRAGMA foreign_keys = ON;
BEGIN IMMEDIATE;
CREATE TEMP TABLE wanted (Id TEXT);
INSERT INTO wanted VALUES $REQUEST_VALUES;
CREATE TEMP TABLE target (Id TEXT);
INSERT INTO target SELECT Id FROM JoinRequests WHERE lower(Id) IN (SELECT lower(Id) FROM wanted) AND UserId IS NULL;
CREATE TEMP TABLE all_found (ok INTEGER CHECK (ok = 1));
INSERT INTO all_found SELECT (SELECT COUNT(*) FROM wanted) > 0
  AND (SELECT COUNT(*) FROM target) = (SELECT COUNT(DISTINCT lower(Id)) FROM wanted);
DELETE FROM AuditEvents WHERE EXISTS (SELECT 1 FROM target r WHERE AuditEvents.Details LIKE 'request:' || lower(r.Id) || '%');
DELETE FROM JoinRequests WHERE Id IN (SELECT Id FROM target);
INSERT INTO AuditEvents (Id, Action, ActorUserId, ProjectId, Details, IpAddress, CreatedAt)
  SELECT lower(hex(randomblob(16))), 'join_request_deleted_by_hand', NULL, NULL, 'request:' || lower(Id), NULL, strftime('%Y-%m-%d %H:%M:%f', 'now') FROM target;
PRAGMA foreign_key_check;
COMMIT;
VACUUM;
PRAGMA wal_checkpoint(TRUNCATE);
SQL
}
delete_requests "$trial"
diff <(counts "$before") <(counts "$trial")
```
3. It prints exactly one line, `0|0|0`, when it worked. `JoinRequests` must be lower by the
   number of ids, and `AuditEvents` lower by their entries plus one new entry per request
   (so it can also be unchanged or higher). If it is right, run it on the live database,
   compare, and finish as for a project (check, start the API, delete the copies):
```
delete_requests "$data/idea-discovery.db"
diff <(counts "$before") <(counts "$data/idea-discovery.db")
sudo ls -l "$data"
docker compose up -d
```

### What stays behind

Deleted data stays in Hetzner's backups for up to **7 days**, and in the copies made
before an update or a restore for up to **30 days**. The copies you took above go after 7 days (or
when you delete them), `latest-consistent.db` holds the old state until the next hourly
copy, and a `rolled-back-*` copy holds it for up to 30 days. Resend and Anthropic keep
what they hold as the privacy notice says; deleting here does not reach them. Tell the
person this when you confirm the deletion. Writing the date and what you did in your own
notes is enough; the app's log of actions records that a deletion happened, with only the
id of the blanked account or the request in it, and no name, address or IP address.

## 9. Before real owners: the release gate

**Passed on 7 December 2026** on build eb8e586, with the M2a release check: a
live draft round trip with translations, the A10 check by hand in both
languages, a forced AI failure, and every item below. Real business owners may
join from then (see the 2026-12-02 release-gate row in
[decisions.md](decisions.md)). Do the items below again on a new server, and
the restore test after big changes.

**Done in the app:**

- The privacy notice, in English and Turkish, at `/privacy`, linked (with no
  "accept" step) from the signed-out home, the sign-in page, the ask-to-join page
  and the room. It names the person responsible and the contact from the two
  `Privacy__` settings, Hetzner, Resend and Anthropic.
- Retention: sign-in and audit IP addresses and devices are blanked after 30 days;
  pre-update and rolled-back database copies are deleted after 30 days and
  `before-deletion-*` copies after 7; Hetzner keeps seven daily backups.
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
5. Accept Resend's and Anthropic's data-processing terms, set a monthly spend
   limit in the Anthropic Console, and check the notice's Anthropic section
   still matches Anthropic's terms (checked 2026-12-02, see
   [integrations.md](integrations.md#claude-api)).

Until deletion exists in the app (M4), a request to delete someone's data is
carried out by hand ("Handling a privacy request").

See the release-gate row in [decisions.md](decisions.md).
