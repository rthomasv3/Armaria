# HTTPS

Armaria itself speaks plain HTTP on port 8080. Put HTTPS in front of it, even if you only
use it at home:

- **Browsers only offer to install the app over HTTPS.** Without it, Armaria works as a web
  page but can't be added to a phone's home screen as an app.
- **Offline reading needs it.** Downloading books to read without a connection uses a
  feature browsers only allow on HTTPS pages.
- **Your password and session travel encrypted.** On plain HTTP anyone on the network can
  read them.

(Browsers treat `http://localhost` as secure, so on the server itself everything works
without HTTPS.)

The usual ways are a reverse proxy with a certificate (Caddy, nginx, Traefik, ...) or a
Cloudflare Tunnel, and examples for three of them follow. They all need a domain name of
your own. If you don't have one, [Tailscale](#tailscale) gives you an HTTPS address that
only your own devices can reach.

## What any proxy needs to do

Caddy and a Cloudflare Tunnel, set up as shown further down, take care of the WebSocket,
header and upload-size points here on their own. The list is for other proxies, and for
working out what's wrong when something doesn't.

- **Forward to port 8080** of the Armaria container.
- **Give Armaria a host name of its own.** It has to be at the root of its address
  (`https://books.example.com/`); it can't be served from a sub-path such as
  `https://example.com/armaria/`.
- **Pass WebSockets through.** The app gets live updates over a WebSocket at
  `/api/live/v1`.
- **Keep the `Host` header as the browser sent it,** port included. Armaria refuses the
  live-updates connection when it doesn't match the address in the browser; the rest of
  the app still works, but pages stop updating on their own.
- **Send `X-Forwarded-For` and `X-Forwarded-Proto`.** Armaria uses them to see each
  visitor's own address (sign-in limits and the log) and to know the visitor used HTTPS
  (the session cookie is then marked Secure). It only believes these headers from a private
  or local address: `10.0.0.0/8`, `172.16.0.0/12`, `192.168.0.0/16`, `127.0.0.0/8`,
  `169.254.0.0/16` and their IPv6 equivalents. That covers a proxy on the same machine, on
  the Docker network or on your home network, and means nobody on the internet can fake
  their address. This is about the address the proxy itself connects from: a proxy that
  reaches Armaria from any other address (from another machine over Tailscale, for one)
  isn't believed, and every visitor then appears to come from the proxy's address.
- **Don't leave port 8080 open to the rest of your network.** Anything there that can
  reach port 8080 directly skips HTTPS, and can send those headers itself. If the proxy is
  in the same Compose file, leave out `ports:` altogether (as in
  [A fuller example](install.md#a-fuller-example)); if it runs on the server itself,
  publish the port only there: `"127.0.0.1:8080:8080"`.
- **Allow request bodies up to 20 MB**, for cover images you upload.

**To check it works:** sign in, then look at **Settings → Logs** (with `ARMARIA_LOG_LEVEL`
at `info`, the default). The sign-in line ends with the address you signed in from. If it
shows the proxy's address instead of yours, the
forwarded headers aren't getting through.

## Caddy

Caddy gets and renews a certificate from Let's Encrypt by itself, and passes WebSockets and
the forwarded headers without any extra settings. Point a domain at your server, open ports
80 and 443, and use this Caddyfile:

```
books.example.com {
    reverse_proxy armaria:8080
}
```

`armaria:8080` works when Caddy runs on the same Docker network as Armaria; otherwise use
the server's address, such as `localhost:8080`.

## nginx

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}

server {
    listen 443 ssl;
    server_name books.example.com;
    ssl_certificate     /etc/ssl/books.example.com/fullchain.pem;
    ssl_certificate_key /etc/ssl/books.example.com/privkey.pem;

    # Cover uploads (nginx allows 1 MB by default).
    client_max_body_size 20m;

    location / {
        proxy_pass http://127.0.0.1:8080;
        proxy_http_version 1.1;
        proxy_set_header Host $http_host;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
        # WebSockets
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
    }
}
```

## Cloudflare Tunnel

A tunnel gives you an HTTPS address without opening any ports: a small `cloudflared`
container connects out to Cloudflare, and Cloudflare sends visitors through it. You need a
domain on Cloudflare.

1. Create a tunnel in your Cloudflare account and copy its token. It's the kind
   `cloudflared` runs from a token alone, with its routes kept at Cloudflare.
2. Add `cloudflared` to your `compose.yaml`, with the token in an `.env` file next to it
   (`TUNNEL_TOKEN=...`):

   ```yaml
   services:
     cloudflared:
       image: cloudflare/cloudflared:latest
       command: tunnel --no-autoupdate run
       environment:
         TUNNEL_TOKEN: ${TUNNEL_TOKEN}
       restart: unless-stopped
   ```

3. Give the tunnel a route to Armaria: a hostname (for example `books.example.com`) and
   the service it goes to, `http://armaria:8080`. `cloudflared` calls this an ingress
   rule.

Cloudflare's Tunnel documentation has the current steps for 1 and 3.

Cloudflare passes WebSockets and the forwarded headers through, and `cloudflared` reaches
Armaria over the Docker network, so its headers are believed.

Don't put a Cloudflare Access sign-in page (or any other login screen) in front of
Armaria. E-readers, and the app's own background requests, can't get through it.

## Tailscale

[Tailscale](https://tailscale.com) gets you HTTPS without a domain name and without
opening any ports. It joins your own devices into a private network, and its Serve feature
gives Armaria an HTTPS address on that network, ending in `.ts.net`, that only those
devices can reach.

Install Tailscale on the server and on each phone, tablet or computer you read on, then
have Tailscale Serve forward to port 8080 on the server. The steps are in Tailscale's
[Serve documentation](https://tailscale.com/docs/reference/tailscale-cli/serve).

Serve runs on the server and reaches Armaria from there, so its headers are believed.

An e-reader that can't run Tailscale can keep using the plain `http://<your server>:8080`
address at home: the catalog and progress sync work without HTTPS.
