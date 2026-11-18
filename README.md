# Quetta Ride

Quetta Ride has two Android apps, one for customers and one for ride partners. The ASP.NET Core 10 API also serves the staff dashboard at `/admin` and real-time updates at `/live`. Production uses PostgreSQL 17 with PostGIS.

## Branches and deployment

Use `develop` for integration and target `main` when a release is ready for the Sarpadi VPS. GitHub Actions verifies changes on both branches and pull requests. A successful push to `main` runs the production deployment job.

Set the GitHub Actions secret `VPS_SSH_KEY` to a deployment key authorized for the VPS `deploy` account. The workflow defaults to the Sarpadi VPS and its pinned public host key in `deploy/vps-known-hosts`. To use a different host, configure the Actions variable `VPS_HOST` and secret `VPS_KNOWN_HOSTS` together. The host serves the API on loopback port 5291, with Nginx providing HTTPS at `ride.sarpadi.com`. The database and private uploads use dedicated Docker volumes.

See [feature coverage](FEATURES.md) and the [deployment workflow](.github/workflows/deploy.yml).
