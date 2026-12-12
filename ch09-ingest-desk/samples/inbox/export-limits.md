---
product: cloud
---
# Export your data and its limits

Workspace owners can export projects, tasks and comments from Settings, then Data, then Export. The export is a ZIP file with one JSON file per project and one CSV file per task list.

## Limits

An export can include up to 50,000 tasks. Larger workspaces must export one project at a time. Attachments are not included in the ZIP. They can be downloaded from each project with the "Download attachments" action, which creates a second ZIP of up to 2 GB. If a project has more attachments than that, the download is split into several files.

## Timing

Small exports finish in under a minute. A workspace with several years of history can take up to an hour. You get an email with a link when it is ready. The link works for seven days, and only the owner who started the export can use it.

## Format

Dates are written in UTC using the ISO 8601 format. Task IDs are stable, so you can compare two exports. Comments keep their author's display name at the time of export. Deleted tasks are not included, even if they are still in the trash.

## Scheduling

On the Business plan, an owner can schedule a weekly export to a storage bucket that they control. Fjordline writes the files with a one-way key, so it can add files but never read or delete them. To set this up, open Settings, then Data, then Scheduled exports, and follow the steps for your storage provider.
