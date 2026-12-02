# Deploying the app

A step-by-step guide for Burak. You do every server, DNS and account step
yourself; nothing here goes into the repository. Wherever you see
`example.com`, use your own domain: it lives only in the server's settings.

What you end up with: one small server in Finland (Hetzner, Helsinki) running two Docker
containers. **Caddy** answers on `https://rooms.<your domain>`, fetches the
HTTPS certificate by itself and passes `/api` to the **API**. The database is
a file on the server's disk. The images are built and published by CI (see
[integrations.md](integrations.md)).

**Until Milestone 2a's release gate is met, this server holds test participants
and invented data only.** See step 9.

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
newest two copies, starts the new build and waits until it is healthy. It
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
the most recent update. What was done after the copy is lost; the replaced
database is kept aside as `rolled-back-<time>.db` (the newest two are kept).
Then:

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
  Protection keys), `backups/` (the newest two pre-update copies and the
  newest two rolled-back databases).
- Certificates: a Docker volume, kept by Docker.
- Settings: `~/idea-discovery/.env`.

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

## 9. Before real owners: the release gate

This deployment holds **test participants and invented data only**. It has
no backups (only the pre-update and rolled-back copies, which are not backups
and hold participants' data: delete them when they are not needed, and they
fall under the retention rules below). Before
real business owners join (now Milestone 2a, see the 2026-12-02 release-gate row), these must exist:

- the privacy notice, naming Resend and, from M2, the AI provider;
- tested backups, and a tested restore, rolling off after 30 days;
- retention periods for session and audit IP addresses, and for the
  pre-update and rolled-back database copies.

See the release-gate row in [decisions.md](decisions.md).
