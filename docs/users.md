# Users

Everyone who uses Armaria has their own account, with their own reading progress, bookmarks
and statuses. Admins add the accounts and choose what each one can do, in
**Settings → Users**.

## Add a user

Choose **Add user** and give the account a username and a password of at least 8
characters. The person signs in with those at your server's address, and can change the
password in **Settings → Account**.

A new user sees every library and can't upload. Both can be set when you add them, or
changed later.

## Admins and users

An account is an **Admin** or a **User**.

- **Users** read and download, and can correct a book's details and cover. They add their
  own e-readers in **Settings → Devices**.
- **Admins** also manage the libraries and the users, read the server's log, and can always
  upload. They see every library.

The account made during setup is an admin. There can be several, and there is always at
least one: the last admin can't be made a user or deleted.

## Uploading

Turn on **Can upload** to let a user add books and comics from the app, to any library they
can see. It's off for a new user. Admins can always upload.

How uploading works is in [Libraries](libraries.md#uploading).

## Library access

Everyone sees every library until you limit them. To limit someone, turn off
**All libraries** for them and switch on the libraries they should see.

A library someone can't see doesn't exist for them: its books aren't in the app, in search,
in the OPDS catalog or in KOReader sync. A change applies at once, in apps that are open
too.

- **A library added later is hidden from limited users** until you switch it on for them.
  Users with **All libraries** on see it at once.
- **To keep a library to one person,** limit everyone else before you add it.
- **Admins see every library,** so this keeps nothing private from an admin.
- **When someone loses a library,** their progress, bookmarks and statuses in it are kept,
  and come back if the library does. Books they downloaded from it are removed from their
  devices. Files already copied to an e-reader stay there.
- **Covers aren't behind the sign-in.** Each cover has a long random address that works
  without signing in, so someone who has that address can still load the picture.

## Changing or removing a user

Open the user in **Settings → Users**.

- **Edit** changes the username, the role, **Can upload** and the libraries. E-readers sign
  in with the username, so after a rename, change it on each of that person's e-readers
  too.
- **Reset password** sets a new password and signs them out everywhere.
- **Delete user** signs them out everywhere and deletes their reading progress, bookmarks,
  reading settings and devices. This can't be undone. The books stay in the library.

You can't change your own role, reset your own password here, or delete yourself: another
admin has to. Change your own password in **Settings → Account**.
