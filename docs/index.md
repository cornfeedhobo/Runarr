# Runarr

Runarr runs jobs against Sonarr and Radarr, on demand or on a schedule.

[Deploy Runarr](deploy.html) with Docker Compose, Helm or a standalone binary.
Open the web UI on port 9797 and set up authentication.

## Run your first job

1. Open **Settings → Apps** and add Sonarr or Radarr. Enter the app's API key
   and a URL that Runarr can reach. Test the connection and save it.
2. Open **Jobs → Add Job** and choose **Find imports with hashed filenames**.
   This scan leaves the files and download queue unchanged.
3. Name the job, select an app and leave the interval blank for manual runs.
   Save the job and select **Run Now**.
4. Open **History** to review the results. To repeat the scan automatically,
   edit the job and set the interval in minutes.

**Search for Missing content** can start downloads. Sonarr searches whole
seasons and may replace existing episodes.

## API

Use the [OpenAPI schema](openapi.json) to explore the endpoints and request
formats. Send your Runarr API key in the `X-Api-Key` header.
