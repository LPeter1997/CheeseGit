# Contributing to CheeseGit

Thanks for helping. CheeseGit is part of the [CheeseSolutions](https://github.com/CheeseSolutions) suite. The suite's
standards live in [CheeseHub](https://github.com/CheeseSolutions/CheeseHub).

## Before you start
- For anything bigger than a small fix, open an issue first so we can agree on the approach.
- Be kind: this project follows the [Code of Conduct](CODE_OF_CONDUCT.md).
- Security problems go through [SECURITY.md](SECURITY.md), not public issues.

## Making a change
1. Fork, then create a branch from the default branch.
2. Build and test as described in the [README](README.md).
3. If users will notice the change, add a changelog fragment in `changes/unreleased/<short-slug>.md`:

   ```markdown
   ---
   type: fixed            # added | changed | fixed | removed | security | deprecated
   ---
   One sentence for users about what changed.
   ```
4. Open a pull request. It needs green CI. PRs are squash-merged, so the PR title becomes the commit message.

## Sign your commits (DCO)
Every commit needs a `Signed-off-by:` line (`git commit -s`). By adding it, you certify the
[Developer Certificate of Origin](https://developercertificate.org/): you wrote the change, or otherwise have the
right to submit it under the project's license. There is no CLA.

## License
CheeseGit is licensed under [GPL-3.0-or-later](LICENSE). Your contributions are licensed the same way.
