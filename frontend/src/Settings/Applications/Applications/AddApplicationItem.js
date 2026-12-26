import PropTypes from 'prop-types';
import React, { Component } from 'react';
import Button from 'Components/Link/Button';
import Link from 'Components/Link/Link';
import Menu from 'Components/Menu/Menu';
import MenuContent from 'Components/Menu/MenuContent';
import { sizes } from 'Helpers/Props';
import AddApplicationPresetMenuItem from './AddApplicationPresetMenuItem';
import styles from './AddApplicationItem.css';

class AddApplicationItem extends Component {

  //
  // Listeners

  onApplicationSelect = () => {
    const {
      implementation,
      implementationName
    } = this.props;

    this.props.onApplicationSelect({ implementation, implementationName });
  };

  //
  // Render

  render() {
    const {
      implementation,
      implementationName,
      presets,
      onApplicationSelect
    } = this.props;

    const hasPresets = !!presets && !!presets.length;

    return (
      <div
        className={styles.application}
      >
        <Link
          className={styles.underlay}
          aria-label={implementationName}
          onPress={this.onApplicationSelect}
        />

        <div className={styles.overlay}>
          <div className={styles.name}>
            {implementationName}
          </div>

          {
            hasPresets &&
              <div className={styles.actions}>
                <Button
                  size={sizes.SMALL}
                  onPress={this.onApplicationSelect}
                >
                  Custom
                </Button>

                <Menu className={styles.presetsMenu}>
                  <Button
                    className={styles.presetsMenuButton}
                    size={sizes.SMALL}
                  >
                    Presets
                  </Button>

                  <MenuContent>
                    {
                      presets.map((preset) => {
                        return (
                          <AddApplicationPresetMenuItem
                            key={preset.name}
                            name={preset.name}
                            implementation={implementation}
                            implementationName={implementationName}
                            onPress={onApplicationSelect}
                          />
                        );
                      })
                    }
                  </MenuContent>
                </Menu>
              </div>
          }
        </div>
      </div>
    );
  }
}

AddApplicationItem.propTypes = {
  implementation: PropTypes.string.isRequired,
  implementationName: PropTypes.string.isRequired,
  presets: PropTypes.arrayOf(PropTypes.object),
  onApplicationSelect: PropTypes.func.isRequired
};

export default AddApplicationItem;
