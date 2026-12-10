# Example settings for tools/deploy.ps1. Copy this file to tools/deploy.local.psd1
# (git ignores that name) and fill in your own values. Never commit real ones.
# The environment variables IDR_DEPLOY_HOST, IDR_DEPLOY_USER and
# IDR_DEPLOY_SSH_CONFIG override these.
@{
  # Required. An address, or an alias from ~/.ssh/config (or from SshConfig below).
  Host      = 'server-alias-or-address'
  # Optional. The server user. Leave empty to let your ssh config decide.
  User      = 'burak'
  # Optional. Path to an ssh config file, passed to ssh and scp as -F.
  SshConfig = ''
}
